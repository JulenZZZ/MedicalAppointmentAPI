using AppointmentAPI.Data;
using AppointmentAPI.DTOs;
using AppointmentAPI.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Security.Claims;

namespace AppointmentAPI.Controllers
{
    /// <summary>
    /// Portal del médico. Cada cuenta con rol Doctor se vincula con su ficha de médico por el email,
    /// así no hace falta cambiar el esquema de la base de datos.
    /// </summary>
    [ApiController]
    [Route("api/doctor-portal")]
    [Authorize(Roles = Roles.Doctor)]
    public class DoctorPortalController : ControllerBase
    {
        private const int MaxUpcomingDays = 60;
        private readonly AppDbContext _context;

        public DoctorPortalController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet("me")]
        public async Task<IActionResult> GetProfile()
        {
            var (doctor, user, error) = await ResolveCurrentDoctorAsync();
            if (error != null) return error;

            return Ok(new DoctorProfileDto
            {
                DoctorId = doctor!.Id,
                UserId = user!.Id,
                Name = doctor.Name,
                Specialization = doctor.Specialization,
                Email = doctor.Email
            });
        }

        /// <summary>Agenda de un día (por defecto hoy, UTC): todas las franjas con su cita, si la tienen.</summary>
        [HttpGet("agenda")]
        public async Task<IActionResult> GetAgenda([FromQuery] string? date)
        {
            var (doctor, _, error) = await ResolveCurrentDoctorAsync();
            if (error != null) return error;

            var targetDate = DateTime.UtcNow.Date;
            if (!string.IsNullOrWhiteSpace(date) &&
                !DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out targetDate))
            {
                return BadRequest(new { message = "Invalid date. Use the format yyyy-MM-dd." });
            }

            var slots = await _context.TimeSlots
                .Where(ts => ts.DoctorId == doctor!.Id && ts.Date.Date == targetDate.Date)
                .OrderBy(ts => ts.StartTime)
                .ToListAsync();

            var slotIds = slots.Select(s => s.Id).ToList();
            var appointments = await _context.Appointments
                .Include(a => a.Patient)
                .Where(a => a.DoctorId == doctor!.Id && slotIds.Contains(a.TimeSlotId) && a.Status != "Cancelled")
                .ToListAsync();
            var appointmentBySlot = appointments
                .GroupBy(a => a.TimeSlotId)
                .ToDictionary(g => g.Key, g => g.First());

            var agendaSlots = slots.Select(slot =>
            {
                appointmentBySlot.TryGetValue(slot.Id, out var appointment);
                return new AgendaSlotDto
                {
                    TimeSlotId = slot.Id,
                    StartTime = slot.StartTime.ToString(@"hh\:mm"),
                    EndTime = slot.EndTime.ToString(@"hh\:mm"),
                    State = appointment != null ? "Booked" : slot.IsAvailable ? "Free" : "Closed",
                    Appointment = appointment == null ? null : new AgendaAppointmentDto
                    {
                        Id = appointment.Id,
                        PatientId = appointment.PatientId,
                        PatientName = appointment.Patient?.Name ?? "Patient",
                        PatientEmail = appointment.Patient?.Email ?? string.Empty,
                        Status = appointment.Status,
                        PaymentStatus = appointment.PaymentStatus
                    }
                };
            }).ToList();

            return Ok(new DoctorAgendaDto
            {
                Date = targetDate.ToString("yyyy-MM-dd"),
                TotalSlots = agendaSlots.Count,
                BookedSlots = agendaSlots.Count(s => s.State == "Booked"),
                FreeSlots = agendaSlots.Count(s => s.State == "Free"),
                CompletedAppointments = appointments.Count(a => a.Status == "Completed"),
                Slots = agendaSlots
            });
        }

        /// <summary>Citas programadas de los próximos días (hoy incluido), en orden cronológico.</summary>
        [HttpGet("appointments/upcoming")]
        public async Task<IActionResult> GetUpcomingAppointments([FromQuery] int days = 7)
        {
            var (doctor, _, error) = await ResolveCurrentDoctorAsync();
            if (error != null) return error;

            if (days < 1 || days > MaxUpcomingDays)
            {
                return BadRequest(new { message = $"Days must be between 1 and {MaxUpcomingDays}." });
            }

            var today = DateTime.UtcNow.Date;
            var lastDay = today.AddDays(days - 1);

            var appointments = await _context.Appointments
                .Include(a => a.TimeSlot)
                .Include(a => a.Patient)
                .Where(a => a.DoctorId == doctor!.Id &&
                            a.Status == "Scheduled" &&
                            a.TimeSlot != null &&
                            a.TimeSlot.Date.Date >= today &&
                            a.TimeSlot.Date.Date <= lastDay)
                .ToListAsync();

            var result = appointments
                .OrderBy(a => a.TimeSlot!.Date)
                .ThenBy(a => a.TimeSlot!.StartTime)
                .Select(ToDoctorAppointmentDto)
                .ToList();

            return Ok(result);
        }

        /// <summary>Marca como completada una cita del propio médico que ya ha empezado.</summary>
        [HttpPut("appointments/{id}/complete")]
        public async Task<IActionResult> CompleteAppointment(int id)
        {
            var (doctor, _, error) = await ResolveCurrentDoctorAsync();
            if (error != null) return error;

            var appointment = await _context.Appointments
                .Include(a => a.TimeSlot)
                .Include(a => a.Patient)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (appointment == null)
            {
                return NotFound(new { message = "The appointment does not exist." });
            }

            // Evitar IDOR: un médico solo gestiona sus propias citas
            if (appointment.DoctorId != doctor!.Id)
            {
                return Forbid();
            }

            if (appointment.Status != "Scheduled")
            {
                return BadRequest(new { message = $"Only scheduled appointments can be completed. This one is {appointment.Status.ToLowerInvariant()}." });
            }

            var nowUtc = DateTime.UtcNow;
            if (appointment.TimeSlot != null &&
                (appointment.TimeSlot.Date.Date > nowUtc.Date ||
                 (appointment.TimeSlot.Date.Date == nowUtc.Date && appointment.TimeSlot.StartTime > nowUtc.TimeOfDay)))
            {
                return BadRequest(new { message = "An appointment cannot be completed before it starts." });
            }

            appointment.Status = "Completed";
            await _context.SaveChangesAsync();

            return Ok(ToDoctorAppointmentDto(appointment));
        }

        private static DoctorAppointmentDto ToDoctorAppointmentDto(Appointment a) => new()
        {
            Id = a.Id,
            TimeSlotId = a.TimeSlotId,
            Date = a.TimeSlot?.Date.ToString("yyyy-MM-dd") ?? string.Empty,
            StartTime = a.TimeSlot?.StartTime.ToString(@"hh\:mm") ?? string.Empty,
            EndTime = a.TimeSlot?.EndTime.ToString(@"hh\:mm") ?? string.Empty,
            PatientId = a.PatientId,
            PatientName = a.Patient?.Name ?? "Patient",
            PatientEmail = a.Patient?.Email ?? string.Empty,
            Status = a.Status,
            PaymentStatus = a.PaymentStatus
        };

        /// <summary>
        /// Busca el usuario del token y su ficha de médico activa. El email se lee de la base de datos,
        /// no del token, para no depender de un dato que pudo cambiar después de iniciar sesión.
        /// </summary>
        private async Task<(Doctor? Doctor, User? User, IActionResult? Error)> ResolveCurrentDoctorAsync()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var userId))
            {
                return (null, null, Unauthorized(new { message = "Invalid token or unidentified user." }));
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null || user.Role != Roles.Doctor)
            {
                return (null, null, Unauthorized(new { message = "Invalid token or unidentified user." }));
            }

            var doctors = await _context.Doctors
                .Where(d => d.Email == user.Email)
                .ToListAsync();

            if (doctors.Count == 0)
            {
                return (null, user, NotFound(new { message = "No doctor profile is linked to this account." }));
            }
            if (doctors.Count > 1)
            {
                return (null, user, Conflict(new { message = "Several doctor profiles share this email. Ask an administrator to fix it." }));
            }

            var doctor = doctors[0];
            if (!doctor.IsActive)
            {
                return (null, user, StatusCode(StatusCodes.Status403Forbidden, new { message = "This doctor profile is inactive." }));
            }

            return (doctor, user, null);
        }
    }
}
