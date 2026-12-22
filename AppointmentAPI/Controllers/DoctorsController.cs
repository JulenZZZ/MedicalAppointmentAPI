using AppointmentAPI.Data;
using AppointmentAPI.DTOs;
using AppointmentAPI.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppointmentAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class DoctorsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public DoctorsController(AppDbContext context)
        {
            _context = context;
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CreateDoctor([FromBody] Doctor doctor)
        {
            // El email vincula la ficha con la cuenta del médico, así que no puede repetirse
            var emailInUse = await _context.Doctors.AnyAsync(d => d.Email == doctor.Email);
            if (emailInUse)
            {
                return BadRequest(new { message = "Another doctor already uses this email." });
            }

            _context.Doctors.Add(doctor);
            await _context.SaveChangesAsync();

            return Ok(new { message = $"Médico {doctor.Name} creado exitosamente." });
        }

        /// <summary>
        /// Crea la cuenta de acceso (rol Doctor) de un médico. El usuario usa el email de la ficha
        /// y la contraseña inicial que indica el administrador.
        /// </summary>
        [HttpPost("{id}/account")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> CreateDoctorAccount(int id, [FromBody] CreateDoctorAccountDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Password) || dto.Password.Length < 8)
            {
                return BadRequest(new { message = "The password must be at least 8 characters long." });
            }

            var doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.Id == id);
            if (doctor == null)
            {
                return NotFound(new { message = "The doctor does not exist." });
            }
            if (!doctor.IsActive)
            {
                return BadRequest(new { message = "Inactive doctors cannot get an account." });
            }

            var sharedEmail = await _context.Doctors.CountAsync(d => d.Email == doctor.Email) > 1;
            if (sharedEmail)
            {
                return Conflict(new { message = "Several doctors share this email. Give this doctor a unique email first." });
            }

            var existingUser = await _context.Users.FirstOrDefaultAsync(u => u.Email == doctor.Email);
            if (existingUser != null)
            {
                return Conflict(new
                {
                    message = existingUser.Role == Roles.Doctor
                        ? "This doctor already has an account."
                        : "This email is already used by another account."
                });
            }

            var user = new User
            {
                Name = doctor.Name,
                Email = doctor.Email,
                Role = Roles.Doctor,
                CreatedAt = DateTime.UtcNow,
                PasswordHash = string.Empty
            };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, dto.Password);

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            return Ok(new { message = $"{doctor.Name} can now sign in with {doctor.Email}.", userId = user.Id, email = user.Email });
        }

        [HttpGet]
        [Authorize(Roles = "Admin,Patient")]
        public async Task<ActionResult<IEnumerable<Doctor>>> GetAllAvailableDoctors([FromQuery] int? doctorId)
        {
            var doctors = await _context.Doctors
                .Where(t => t.IsActive)
                .ToListAsync();

            return Ok(doctors);
        }

        /// <summary>Ids de los médicos que ya tienen cuenta de acceso (rol Doctor).</summary>
        [HttpGet("with-accounts")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<ActionResult<IEnumerable<int>>> GetDoctorIdsWithAccounts()
        {
            var doctorEmails = _context.Users
                .Where(u => u.Role == Roles.Doctor)
                .Select(u => u.Email);

            var ids = await _context.Doctors
                .Where(d => doctorEmails.Contains(d.Email))
                .Select(d => d.Id)
                .ToListAsync();

            return Ok(ids);
        }

        [HttpGet("available")]
        [Authorize(Roles = "Admin,Patient")]
        public async Task<ActionResult<IEnumerable<TimeSlotDto>>> GetAllAvailableTimeSlots([FromQuery] string? date)
        {
            var today = DateTime.UtcNow.Date;
            var currentTime = DateTime.UtcNow.TimeOfDay;

            var query = _context.TimeSlots
                .Include(t => t.Doctor)
                .Where(t => t.IsAvailable &&
                            (t.Date.Date > today || (t.Date.Date == today && t.StartTime > currentTime)));

            if (!string.IsNullOrWhiteSpace(date) && DateTime.TryParse(date, out var parsedDate))
            {
                var targetDate = parsedDate.Date;
                query = query.Where(t => t.Date.Date == targetDate);
            }

            var slots = await query
                .OrderBy(t => t.Date)
                .ThenBy(t => t.StartTime)
                .ToListAsync();

            var result = slots.Select(ts => new TimeSlotDto
            {
                Id = ts.Id,
                DoctorId = ts.DoctorId,
                DoctorName = ts.Doctor.Name,
                Specialization = ts.Doctor.Specialization,
                Date = ts.Date.ToString("yyyy-MM-dd"),
                StartTime = ts.StartTime.ToString(@"hh\:mm"),
                EndTime = ts.EndTime.ToString(@"hh\:mm"),
                IsAvailable = ts.IsAvailable
            }).ToList();

            return Ok(result);
        }

        [HttpGet("{doctorId}/available-timeslots")]
        [Authorize(Roles = "Admin,Patient")]
        public async Task<IActionResult> GetAvailableSlots(int doctorId, [FromQuery] DateTime? date)
        {
            var today = DateTime.UtcNow.Date;
            var currentTime = DateTime.UtcNow.TimeOfDay;

            var query = _context.TimeSlots
                .Include(ts => ts.Doctor)
                .Where(ts => ts.DoctorId == doctorId &&
                             ts.IsAvailable &&
                             (ts.Date.Date > today || (ts.Date.Date == today && ts.StartTime > currentTime)));

            if (date.HasValue)
            {
                var targetDate = date.Value.Date;
                query = query.Where(ts => ts.Date.Date == targetDate);
            }

            var slots = await query
                .OrderBy(ts => ts.Date)
                .ThenBy(ts => ts.StartTime)
                .ToListAsync();

            var result = slots.Select(ts => new TimeSlotDto
            {
                Id = ts.Id,
                DoctorId = ts.DoctorId,
                DoctorName = ts.Doctor.Name,
                Specialization = ts.Doctor.Specialization,
                Date = ts.Date.ToString("yyyy-MM-dd"),
                StartTime = ts.StartTime.ToString(@"hh\:mm"),
                EndTime = ts.EndTime.ToString(@"hh\:mm"),
                IsAvailable = ts.IsAvailable
            }).ToList();

            return Ok(result);
        }
    }
}