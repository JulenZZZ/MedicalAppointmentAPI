using System.ComponentModel.DataAnnotations;

namespace AppointmentAPI.DTOs
{
    /// <summary>Datos que envía el administrador para dar acceso a un médico.</summary>
    public class CreateDoctorAccountDto
    {
        [Required]
        [MinLength(8, ErrorMessage = "The password must be at least 8 characters long.")]
        public string Password { get; set; } = string.Empty;
    }

    public class DoctorProfileDto
    {
        public int DoctorId { get; set; }
        public int UserId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Specialization { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
    }

    /// <summary>Paciente de una cita, tal como lo ve su médico.</summary>
    public class AgendaAppointmentDto
    {
        public int Id { get; set; }
        public int PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string PatientEmail { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string PaymentStatus { get; set; } = string.Empty;
    }

    /// <summary>Una franja de la agenda del médico: libre, reservada o cerrada.</summary>
    public class AgendaSlotDto
    {
        public int TimeSlotId { get; set; }
        public string StartTime { get; set; } = string.Empty;
        public string EndTime { get; set; } = string.Empty;
        // "Booked" (tiene cita), "Free" (se puede reservar) o "Closed" (pasada o bloqueada sin cita)
        public string State { get; set; } = string.Empty;
        public AgendaAppointmentDto? Appointment { get; set; }
    }

    public class DoctorAgendaDto
    {
        public string Date { get; set; } = string.Empty;
        public int TotalSlots { get; set; }
        public int BookedSlots { get; set; }
        public int FreeSlots { get; set; }
        public int CompletedAppointments { get; set; }
        public List<AgendaSlotDto> Slots { get; set; } = new();
    }

    public class DoctorAppointmentDto
    {
        public int Id { get; set; }
        public int TimeSlotId { get; set; }
        public string Date { get; set; } = string.Empty;
        public string StartTime { get; set; } = string.Empty;
        public string EndTime { get; set; } = string.Empty;
        public int PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string PatientEmail { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string PaymentStatus { get; set; } = string.Empty;
    }
}
