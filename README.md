# 🏥 YourMed (`AppointmentAPI`) — Medical Appointment API

![.NET](https://img.shields.io/badge/.NET%208.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![SQL Server](https://img.shields.io/badge/Azure%20SQL%20/%20SQL%20Server-CC292B?style=for-the-badge&logo=microsoft-sql-server&logoColor=white)
![Entity Framework](https://img.shields.io/badge/EF%20Core%208.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![JWT](https://img.shields.io/badge/JWT-black?style=for-the-badge&logo=JSON%20web%20tokens)

`AppointmentAPI` is the RESTful Web API behind **YourMed**. It is built with **ASP.NET Core 8** and **Entity Framework Core 8** on **Azure SQL / SQL Server**, and provides role-based access control with JWT, transactional booking and cancellation, a self-refreshing demo schedule and automated unit tests.

🔗 **Live frontend:** [yourmed-phi.vercel.app](https://yourmed-phi.vercel.app) — source: [MedicalAppointmentAPP](https://github.com/JulenZZZ/MedicalAppointmentAPP)  
☁️ **Hosting:** Azure App Service + Azure SQL Database

---

## 🚀 Features

### ✅ Implemented
- **JWT authentication and role-based access:** tokens signed with HMAC-SHA256 and valid for 2 hours; passwords hashed with ASP.NET Core Identity's `PasswordHasher<User>`. Two roles: `Patient` and `Admin`.
- **Safe registration:** `POST /api/auth/register` always creates a `Patient`, whatever role the request sends, so nobody can register as `Admin`.
- **Ownership checks:** patients can only read and cancel their own appointments; other patients' appointments return `403 Forbidden`.
- **Transactional booking and cancellation:** booking a slot creates the `Appointment` and its `Payment` together and marks the slot as taken; cancelling sets the appointment to `Cancelled`, the payment to `Refunded` and frees the slot. Both run inside an explicit transaction wrapped in `CreateExecutionStrategy()`, so they work with Azure SQL's transient-fault retries (`EnableRetryOnFailure`).
- **No double booking:** a slot that is already taken cannot be booked again.
- **Self-refreshing demo schedule (`DbSeeder`):** on startup it deactivates expired free slots (keeping past appointment history) and generates slots for the next 4 days for active doctors, so the live demo always has availability.
- **Only upcoming slots:** availability endpoints exclude past dates and slots that have already started today.
- **Cold-start endpoint:** a public `GET /` health check that the frontend calls to wake the Azure free-tier server.
- **Fail-fast configuration:** the API refuses to start if `Jwt:Key` is missing or shorter than 32 bytes, instead of falling back to a default key.

### 🔮 Roadmap
- **Doctor role and practitioner endpoints:** let doctors manage their own availability and consultation notes.
- **Stripe sandbox webhooks:** replace the simulated payment with Stripe Checkout and webhook verification.
- **Email and `.ics` invites:** confirmation emails for bookings and cancellations.

---

## 📍 Endpoints

All endpoints except `GET /`, `register` and `login` require a valid `Authorization: Bearer <token>` header.

### 🩺 Health check
| Method | Route | Access | Description |
|---|---|---|---|
| `GET` | `/` | Public | Returns `"Appointment API running!"`. Used for health checks and cold-start wake-up. |

### 🔓 Authentication
| Method | Route | Access | Description |
|---|---|---|---|
| `POST` | `/api/auth/register` | Public | Creates a new `Patient` account. |
| `POST` | `/api/auth/login` | Public | Validates credentials and returns a JWT with the user's id, name, email and role. |
| `GET` | `/api/auth/profile` | Any signed-in user | Returns the profile stored in the token. |

### 👨‍⚕️ Doctors & availability
| Method | Route | Access | Description |
|---|---|---|---|
| `GET` | `/api/doctors` | `Patient`, `Admin` | Lists doctors. |
| `POST` | `/api/doctors` | `Admin` | Creates a doctor. |
| `GET` | `/api/doctors/available?date=YYYY-MM-DD` | `Patient`, `Admin` | Upcoming free slots across all active doctors; `date` is optional. |
| `GET` | `/api/doctors/{doctorId}/available-timeslots?date=YYYY-MM-DD` | `Patient`, `Admin` | Upcoming free slots for one doctor; `date` is optional. |

### 📅 Time slots
| Method | Route | Access | Description |
|---|---|---|---|
| `POST` | `/api/timeslots` | `Admin` | Creates a time slot for a doctor; duplicates are rejected. |

### 💳 Appointments
| Method | Route | Access | Description |
|---|---|---|---|
| `GET` | `/api/appointments/my-appointments` | `Patient`, `Admin` | Appointments of the signed-in user, with payment status. |
| `GET` | `/api/appointments/{id}` | `Patient` (own), `Admin` | One appointment. |
| `POST` | `/api/appointments` | `Patient` | Books a free slot and records a simulated payment. |
| `PUT` | `/api/appointments/{id}/cancel` | `Patient` (own), `Admin` | Cancels the appointment, refunds the payment and frees the slot. |

---

## 📂 Data Model

- **User:** credentials (hashed password) and role (`Patient` / `Admin`).
- **Doctor:** name, specialization and active status (`IsActive`).
- **TimeSlot:** a 30-minute interval for a doctor on a date, with an availability flag.
- **Appointment:** links patient, doctor and time slot, with status `Scheduled`, `Completed` or `Cancelled`.
- **Payment:** amount, method and status (`Paid`, `Pending`, `Refunded`) of an appointment.

---

## 🏛️ Project Structure

```text
AppointmentAPI.sln
├── AppointmentAPI/                 # Web API project (.NET 8)
│   ├── Controllers/                # Auth, Doctors, TimeSlots, Appointments
│   ├── DTOs/                       # Request and response models
│   ├── Data/
│   │   ├── AppDbContext.cs         # EF Core context and model configuration
│   │   └── DbSeeder.cs             # Demo users, doctors and rolling schedule
│   ├── Entities/                   # User, Doctor, TimeSlot, Appointment, Payment, Roles
│   ├── Migrations/                 # EF Core migrations
│   ├── Properties/PublishProfiles/ # Azure App Service publish profile
│   ├── Program.cs                  # Services, JWT, CORS and middleware
│   └── appsettings.json            # Non-secret settings (secrets go in user-secrets / Azure)
│
├── AppointmentAPI.Tests/           # xUnit tests with EF Core InMemory and Moq
└── .github/workflows/              # CI: tests on every push and pull request
```

---

## 🛠️ Tech Stack

- **Framework:** ASP.NET Core 8 Web API
- **ORM:** Entity Framework Core 8 (code first, migrations, execution strategies)
- **Database:** Azure SQL Database / SQL Server
- **Security:** JWT Bearer authentication, `PasswordHasher<User>`, CORS policy for the frontend
- **Testing:** xUnit, EF Core InMemory and Moq, run in CI with GitHub Actions
- **Hosting:** Azure App Service

---

## 🏁 Getting Started Locally

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) for the API, and the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) to run the test project.
- SQL Server or SQL Server LocalDB.
- EF Core tools: `dotnet tool install --global dotnet-ef`

### Configuration & Run
1. **Clone the repository:**
   ```bash
   git clone https://github.com/JulenZZZ/MedicalAppointmentAPI.git
   cd MedicalAppointmentAPI
   ```
2. **Configure secrets with user-secrets** (never commit them to `appsettings.json`):
   ```bash
   cd AppointmentAPI
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\MSSQLLocalDB;Database=MedicalAppointmentsDb;Trusted_Connection=True;TrustServerCertificate=True;"
   dotnet user-secrets set "Jwt:Key" "<a random key of at least 32 characters>"
   ```
   `Jwt:Issuer` (`AppointmentAPI`) and `Jwt:Audience` (`AppointmentAngularClient`) are already set in `appsettings.json`.
3. **Apply the migrations:**
   ```bash
   dotnet ef database update
   ```
4. **Run the API:**
   ```bash
   dotnet run --urls https://localhost:7108
   ```
   `https://localhost:7108` is the URL the frontend uses in development (`launchSettings.json` is not committed, so the port is set explicitly). On startup the API runs `DbSeeder.SeedAsync()` to create the demo data.

### Azure configuration
In the App Service, under **Settings → Environment variables**, set:
- `Jwt__Key` — the signing key (at least 32 bytes). Changing it signs out every user.
- Connection string `DefaultConnection` — the Azure SQL connection string.

The API is published to Azure with the Visual Studio publish profile in `Properties/PublishProfiles`.

---

## 🧪 Testing

```bash
dotnet test
```

The **Backend .NET Tests** GitHub Actions workflow runs the suite on every push and pull request to `main`. The 14 tests use EF Core InMemory, so they need no database:

| Area | What is verified |
|---|---|
| **Auth** | Registration always assigns the `Patient` role and rejects duplicate emails; login returns a JWT for valid credentials and rejects wrong passwords; there is no public admin reset endpoint. |
| **Appointments** | Booking marks the slot as taken and rejects already-booked slots; patients only see their own appointments and get `403` when reading or cancelling someone else's. |
| **Doctors & availability** | Expired slots are excluded from availability; `DbSeeder` deactivates expired free slots and generates future ones. |
| **Time slots** | Duplicate slots are rejected; slot creation is restricted to authorized roles. |

---

## 🔑 Demo Account

`DbSeeder` creates demo patients and doctors. The frontend's **Demo Patient Access** button uses:

- **Email:** `sarah.jenkins@example.com`
- **Password:** `Patient123!`
- **Role:** `Patient`
