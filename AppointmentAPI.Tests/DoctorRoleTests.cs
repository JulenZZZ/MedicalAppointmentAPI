using AppointmentAPI.Controllers;
using AppointmentAPI.Data;
using AppointmentAPI.DTOs;
using AppointmentAPI.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace AppointmentAPI.Tests
{
    public class DoctorRoleTests
    {
        private static readonly DateTime Today = DateTime.UtcNow.Date;

        private static AppDbContext NewContext() =>
            new(new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);

        private static void SignIn(ControllerBase controller, int userId, string role)
        {
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role)
            }, "Test");
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            };
        }

        private static Doctor AddDoctor(AppDbContext context, int id, string email, bool active = true)
        {
            var doctor = new Doctor { Id = id, Name = $"Dr. {id}", Specialization = "Cardiology", Email = email, IsActive = active };
            context.Doctors.Add(doctor);
            return doctor;
        }

        private static User AddUser(AppDbContext context, int id, string email, string role, string name = "User")
        {
            var user = new User { Id = id, Name = name, Email = email, Role = role, PasswordHash = "x", CreatedAt = DateTime.UtcNow };
            context.Users.Add(user);
            return user;
        }

        private static TimeSlot AddSlot(AppDbContext context, int id, int doctorId, DateTime date, int hour, bool available)
        {
            var slot = new TimeSlot
            {
                Id = id, DoctorId = doctorId, Date = date,
                StartTime = new TimeSpan(hour, 0, 0), EndTime = new TimeSpan(hour, 30, 0), IsAvailable = available
            };
            context.TimeSlots.Add(slot);
            return slot;
        }

        private static Appointment AddAppointment(AppDbContext context, int id, TimeSlot slot, int patientId, string status = "Scheduled")
        {
            var appointment = new Appointment { Id = id, TimeSlotId = slot.Id, DoctorId = slot.DoctorId, PatientId = patientId, Status = status };
            context.Appointments.Add(appointment);
            return appointment;
        }

        /// <summary>Médico 1 con cuenta (usuario 50), paciente 7 y médico 2 sin cuenta.</summary>
        private static AppDbContext SeedClinic()
        {
            var context = NewContext();
            AddDoctor(context, 1, "emily@yourmed.com");
            AddDoctor(context, 2, "marcus@yourmed.com");
            AddUser(context, 50, "emily@yourmed.com", Roles.Doctor, "Dr. 1");
            AddUser(context, 7, "sarah@example.com", Roles.Patient, "Sarah Jenkins");
            context.SaveChanges();
            return context;
        }

        private static DoctorPortalController PortalFor(AppDbContext context, int userId = 50)
        {
            var controller = new DoctorPortalController(context);
            SignIn(controller, userId, Roles.Doctor);
            return controller;
        }

        // ---------- Alta de cuenta de médico (Admin) ----------

        [Fact]
        public async Task CreateDoctorAccount_CreatesDoctorUserWithHashedPassword()
        {
            var context = SeedClinic();
            var controller = new DoctorsController(context);

            var result = await controller.CreateDoctorAccount(2, new CreateDoctorAccountDto { Password = "Secret123!" });

            Assert.IsType<OkObjectResult>(result);
            var user = await context.Users.SingleAsync(u => u.Email == "marcus@yourmed.com");
            Assert.Equal(Roles.Doctor, user.Role);
            Assert.Equal("Dr. 2", user.Name);
            Assert.NotEqual("Secret123!", user.PasswordHash);
            Assert.Equal(PasswordVerificationResult.Success,
                new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, "Secret123!"));
        }

        [Fact]
        public async Task CreateDoctorAccount_ReturnsConflict_WhenDoctorAlreadyHasAccount()
        {
            var context = SeedClinic();

            var result = await new DoctorsController(context).CreateDoctorAccount(1, new CreateDoctorAccountDto { Password = "Secret123!" });

            Assert.IsType<ConflictObjectResult>(result);
            Assert.Equal(1, await context.Users.CountAsync(u => u.Email == "emily@yourmed.com"));
        }

        [Fact]
        public async Task CreateDoctorAccount_DoesNotTakeOverAnExistingPatientAccount()
        {
            var context = SeedClinic();
            AddUser(context, 8, "marcus@yourmed.com", Roles.Patient);
            await context.SaveChangesAsync();

            var result = await new DoctorsController(context).CreateDoctorAccount(2, new CreateDoctorAccountDto { Password = "Secret123!" });

            Assert.IsType<ConflictObjectResult>(result);
            Assert.Equal(Roles.Patient, (await context.Users.SingleAsync(u => u.Id == 8)).Role);
        }

        [Theory]
        [InlineData(99, "Secret123!", typeof(NotFoundObjectResult))]
        [InlineData(2, "short", typeof(BadRequestObjectResult))]
        public async Task CreateDoctorAccount_RejectsUnknownDoctorOrWeakPassword(int doctorId, string password, Type expected)
        {
            var context = SeedClinic();

            var result = await new DoctorsController(context).CreateDoctorAccount(doctorId, new CreateDoctorAccountDto { Password = password });

            Assert.IsType(expected, result);
            Assert.False(await context.Users.AnyAsync(u => u.Email == "marcus@yourmed.com"));
        }

        [Fact]
        public async Task CreateDoctorAccount_RejectsInactiveDoctor()
        {
            var context = SeedClinic();
            AddDoctor(context, 3, "robert@yourmed.com", active: false);
            await context.SaveChangesAsync();

            var result = await new DoctorsController(context).CreateDoctorAccount(3, new CreateDoctorAccountDto { Password = "Secret123!" });

            Assert.IsType<BadRequestObjectResult>(result);
        }

        [Fact]
        public async Task CreateDoctor_RejectsDuplicateEmail()
        {
            var context = SeedClinic();

            var result = await new DoctorsController(context).CreateDoctor(
                new Doctor { Name = "Dr. Copy", Specialization = "Cardiology", Email = "emily@yourmed.com" });

            Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal(2, await context.Doctors.CountAsync());
        }

        [Fact]
        public async Task GetDoctorIdsWithAccounts_ReturnsOnlyDoctorsWithDoctorUsers()
        {
            var context = SeedClinic();
            AddDoctor(context, 3, "sarah@example.com"); // mismo email que un paciente: no cuenta
            await context.SaveChangesAsync();

            var result = await new DoctorsController(context).GetDoctorIdsWithAccounts();

            var ids = Assert.IsAssignableFrom<IEnumerable<int>>(Assert.IsType<OkObjectResult>(result.Result).Value);
            Assert.Equal(new[] { 1 }, ids);
        }

        // ---------- Portal del médico ----------

        [Fact]
        public async Task GetProfile_ReturnsTheLinkedDoctor()
        {
            var context = SeedClinic();

            var result = await PortalFor(context).GetProfile();

            var profile = Assert.IsType<DoctorProfileDto>(Assert.IsType<OkObjectResult>(result).Value);
            Assert.Equal(1, profile.DoctorId);
            Assert.Equal(50, profile.UserId);
        }

        [Fact]
        public async Task Portal_RejectsUserWithoutLinkedOrActiveDoctor()
        {
            var context = SeedClinic();
            AddUser(context, 51, "nobody@yourmed.com", Roles.Doctor);
            AddDoctor(context, 3, "robert@yourmed.com", active: false);
            AddUser(context, 52, "robert@yourmed.com", Roles.Doctor);
            await context.SaveChangesAsync();

            Assert.IsType<NotFoundObjectResult>(await PortalFor(context, 51).GetProfile());
            Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(await PortalFor(context, 52).GetProfile()).StatusCode);
        }

        [Fact]
        public async Task Portal_RejectsTokenOfAUserWhoIsNotADoctor()
        {
            var context = SeedClinic();

            // Un paciente con un token que dijera "Doctor" no debe entrar: el rol se comprueba en la base de datos
            var result = await PortalFor(context, 7).GetProfile();

            Assert.IsType<UnauthorizedObjectResult>(result);
        }

        [Fact]
        public async Task GetAgenda_ShowsBookedFreeAndClosedSlotsOfTheDay()
        {
            var context = SeedClinic();
            var booked = AddSlot(context, 10, 1, Today, 9, available: false);
            AddSlot(context, 11, 1, Today, 10, available: true);
            AddSlot(context, 12, 1, Today, 11, available: false);           // cerrada, sin cita
            var cancelledSlot = AddSlot(context, 13, 1, Today, 12, available: true);
            AddSlot(context, 20, 2, Today, 9, available: true);              // otro médico
            AddSlot(context, 30, 1, Today.AddDays(1), 9, available: true);   // otro día
            AddAppointment(context, 100, booked, 7);
            AddAppointment(context, 101, cancelledSlot, 7, "Cancelled");
            await context.SaveChangesAsync();

            var result = await PortalFor(context).GetAgenda(null);

            var agenda = Assert.IsType<DoctorAgendaDto>(Assert.IsType<OkObjectResult>(result).Value);
            Assert.Equal(Today.ToString("yyyy-MM-dd"), agenda.Date);
            Assert.Equal(new[] { 10, 11, 12, 13 }, agenda.Slots.Select(s => s.TimeSlotId));
            Assert.Equal(new[] { "Booked", "Free", "Closed", "Free" }, agenda.Slots.Select(s => s.State));
            Assert.Equal("Sarah Jenkins", agenda.Slots[0].Appointment!.PatientName);
            Assert.Null(agenda.Slots[3].Appointment);
            Assert.Equal((4, 1, 2), (agenda.TotalSlots, agenda.BookedSlots, agenda.FreeSlots));
        }

        [Fact]
        public async Task GetAgenda_AcceptsADateAndRejectsInvalidOnes()
        {
            var context = SeedClinic();
            AddSlot(context, 30, 1, Today.AddDays(1), 9, available: true);
            await context.SaveChangesAsync();
            var portal = PortalFor(context);

            var agenda = Assert.IsType<DoctorAgendaDto>(Assert.IsType<OkObjectResult>(
                await portal.GetAgenda(Today.AddDays(1).ToString("yyyy-MM-dd"))).Value);

            Assert.Single(agenda.Slots);
            Assert.IsType<BadRequestObjectResult>(await portal.GetAgenda("21/12/2026"));
        }

        [Fact]
        public async Task GetUpcomingAppointments_ReturnsOnlyOwnScheduledAppointmentsInRange()
        {
            var context = SeedClinic();
            var later = AddAppointment(context, 100, AddSlot(context, 10, 1, Today.AddDays(2), 9, false), 7);
            var sooner = AddAppointment(context, 101, AddSlot(context, 11, 1, Today.AddDays(1), 15, false), 7);
            AddAppointment(context, 102, AddSlot(context, 12, 1, Today.AddDays(1), 10, false), 7, "Cancelled");
            AddAppointment(context, 103, AddSlot(context, 13, 1, Today.AddDays(-1), 9, false), 7);   // pasada
            AddAppointment(context, 104, AddSlot(context, 14, 1, Today.AddDays(20), 9, false), 7);   // fuera de rango
            AddAppointment(context, 105, AddSlot(context, 15, 2, Today.AddDays(1), 9, false), 7);    // otro médico
            await context.SaveChangesAsync();

            var result = await PortalFor(context).GetUpcomingAppointments(7);

            var list = Assert.IsAssignableFrom<IEnumerable<DoctorAppointmentDto>>(Assert.IsType<OkObjectResult>(result).Value).ToList();
            Assert.Equal(new[] { sooner.Id, later.Id }, list.Select(a => a.Id));
            Assert.Equal("sarah@example.com", list[0].PatientEmail);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(61)]
        public async Task GetUpcomingAppointments_RejectsOutOfRangeDays(int days)
        {
            Assert.IsType<BadRequestObjectResult>(await PortalFor(SeedClinic()).GetUpcomingAppointments(days));
        }

        [Fact]
        public async Task CompleteAppointment_MarksAStartedAppointmentAsCompleted()
        {
            var context = SeedClinic();
            AddAppointment(context, 100, AddSlot(context, 10, 1, Today.AddDays(-1), 9, false), 7);
            await context.SaveChangesAsync();

            var result = await PortalFor(context).CompleteAppointment(100);

            var dto = Assert.IsType<DoctorAppointmentDto>(Assert.IsType<OkObjectResult>(result).Value);
            Assert.Equal("Completed", dto.Status);
            Assert.Equal("Completed", (await context.Appointments.FindAsync(100))!.Status);
        }

        [Fact]
        public async Task CompleteAppointment_ForbidsOtherDoctorsAppointments()
        {
            var context = SeedClinic();
            AddAppointment(context, 100, AddSlot(context, 10, 2, Today.AddDays(-1), 9, false), 7);
            await context.SaveChangesAsync();

            var result = await PortalFor(context).CompleteAppointment(100);

            Assert.IsType<ForbidResult>(result);
            Assert.Equal("Scheduled", (await context.Appointments.FindAsync(100))!.Status);
        }

        [Fact]
        public async Task CompleteAppointment_RejectsFutureCancelledOrMissingAppointments()
        {
            var context = SeedClinic();
            AddAppointment(context, 100, AddSlot(context, 10, 1, Today.AddDays(1), 9, false), 7);
            AddAppointment(context, 101, AddSlot(context, 11, 1, Today.AddDays(-1), 9, false), 7, "Cancelled");
            await context.SaveChangesAsync();
            var portal = PortalFor(context);

            Assert.IsType<BadRequestObjectResult>(await portal.CompleteAppointment(100));
            Assert.IsType<BadRequestObjectResult>(await portal.CompleteAppointment(101));
            Assert.IsType<NotFoundObjectResult>(await portal.CompleteAppointment(999));
            Assert.Equal("Scheduled", (await context.Appointments.FindAsync(100))!.Status);
        }
    }
}
