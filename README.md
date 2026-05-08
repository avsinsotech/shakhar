# Sahkar AVS Backend

A robust financial services API built with **.NET 8** for cooperative banking and financial growth sectors ("Sahkar"). This project manages core banking operations, customer KYC with enterprise-grade encryption, and utility payment integrations.

---

## 🚀 Key Features

- **Clean Architecture:** Built with modern Web API principles — Controllers → Services → Repositories.
- **PostgreSQL Ready:** Optimized for PostgreSQL with specific handling for legacy timestamp behaviors.
- **Enterprise Security:**
  - **AES-256 Encryption:** PII data (Aadhar, PAN, OVD numbers, Address Proof) is encrypted at rest using custom EF Core Value Converters.
  - **OTP Authentication:** Secure registration and login via SMS-based OTP (GrowwSaaS integration).
  - **4-Digit PIN Auth:** App users authenticate with a secure PIN after OTP verification.
- **Advanced Dashboard:** Rich administrative UI with real-time stats, CKYC reporting, and Excel data import.
- **Excel Automation:** Dynamic header detection for bulk customer data import via `.csv` / `.xlsx` files.
- **Swagger API Docs:** Full OpenAPI documentation available at `/swagger`.

---

## 📂 Project File Structure

```
shakhar app/
├── Controllers/                   # API route handlers
│   ├── AdminController.cs         # Admin dashboard, stats, CKYC reporting
│   ├── AdminMembershipController.cs # Membership application review
│   ├── AuthController.cs          # OTP send/verify, registration, PIN management
│   ├── CustomerProfileController.cs # KYC form submission and retrieval
│   ├── DocumentController.cs      # Customer document uploads
│   ├── Fasttagcontroller.cs       # FASTag application lifecycle
│   ├── Frdcontroller.cs           # Fixed Recurring Deposit (FRD) management
│   ├── Fundtransfercontroller.cs  # Fund transfers and transaction history
│   ├── LoanApplicationController.cs # Loan application submission
│   ├── MembershipApplicationController.cs # Society membership applications
│   ├── MobileRechargeController.cs # Mobile recharge service
│   ├── RDAccountController.cs     # Recurring Deposit (RD) account management
│   └── SavingsAccountController.cs # Savings account application
│
├── Services/                      # Business logic layer (Interface + Implementation)
│   ├── IAadharService.cs / AadharService.cs         # Aadhar OVD verification
│   ├── IPanService.cs / PanService.cs               # PAN card verification
│   ├── ISmsService.cs / GrowwSaaS_SmsService.cs     # SMS OTP dispatch
│   ├── IDocumentService.cs / DocumentService.cs     # File storage management
│   ├── IMembershipApplicationService.cs / MembershipApplicationService.cs
│   ├── IFrdService.cs / Frdservice.cs               # FRD business logic
│   ├── ISavingsAccountService.cs / SavingsAccountService.cs
│   ├── ILoanApplicationService.cs / LoanApplicationService.cs
│   ├── IMobileRechargeService.cs / MobileRechargeService.cs
│   ├── IRDAccountService.cs / RDAccountService.cs
│   ├── IFastTagService.cs / Fasttagservice.cs
│   └── IFundTransferService.cs / Fundtransferservice.cs
│
├── Models/                        # EF Core entity models
│   ├── AadharData.cs, PanData.cs  # KYC verification data
│   ├── AppUser.cs                 # Staff/app user accounts
│   ├── Admin.cs                   # Global admin credentials
│   ├── CustomerFullDetails.cs     # Complete KYC profile (encrypted fields)
│   ├── CustomerDocument.cs        # Document upload tracking
│   ├── MembershipApplication.cs   # Society membership forms
│   ├── FrdAccount.cs, RDAccount.cs # Deposit accounts
│   ├── LoanApplication.cs         # Loan request data
│   ├── SavingsAccountApplication.cs
│   ├── FastTagApplication.cs      # FASTag vehicle applications
│   ├── FundTransaction.cs         # Financial transaction ledger
│   ├── MobileRechargeOrder.cs     # Recharge orders
│   ├── OtpRecord.cs               # OTP verification records
│   └── BankLogoDetails.cs         # Bank branding (logo, letterhead)
│
├── DTOs/                          # Data Transfer Objects (request/response shapes)
├── Data/
│   └── AppDbContext.cs            # EF Core DbContext with all table mappings,
│                                  # AES-256 value converters, and relationship configs
├── Helpers/
│   └── EncryptionHelper.cs        # AES-256 encryption/decryption utilities
├── Migrations/                    # EF Core database migration history
├── wwwroot/
│   └── admin/                     # Admin frontend (HTML/CSS/JS dashboard)
│       ├── login.html
│       ├── dashboard.html
│       └── print.html
├── Program.cs                     # App bootstrap, DI registration, middleware pipeline
├── appsettings.json               # Connection strings, encryption key config
├── schema.sql                     # Full PostgreSQL schema (all tables + indexes)
├── migration_script.sql           # Incremental migration scripts
├── add_pin_to_appusers.sql        # Patch: adds PIN column to tbl_AppUsers
└── web.config                     # IIS deployment configuration
```

---

## 📊 Full Database Schema

The application uses **PostgreSQL** with 15+ tables managed via EF Core. Run `schema.sql` to initialize all tables and indexes.

### Core Identity Tables

| Table | Primary Key | Description |
|---|---|---|
| `admin` | `ID` (auto) | Global admin login credentials. Seeded with default admin. |
| `tbl_AppUsers` | `ID` (auto) | Staff/mobile app user accounts. Stores `Username`, `MobileNo`, `BranchName`, `IsActive`, and 4-digit `PIN`. |
| `Users` | `Id` (auto) | Minimal user registration record for OTP onboarding (`PhoneNumber`, `IsVerified`). |
| `tbl_MobileOTPLogin` | `Id` (auto) | OTP session records: `MobileNumber`, `OTP`, `ExpiryTime`, `AttemptCount`, `IsVerified`. |

### KYC & Customer Profile Tables

| Table | Primary Key | Description |
|---|---|---|
| `tbl_CustomerFullDetails` | `ReferenceID` (auto) | Complete KYC profile. Stores all personal info, addresses, nominee details, OVD documents (3 types). Sensitive fields (`AadharNumber`, `PanNumber`, `OVDNumber_*`, `AddressProofNumber`) are **AES-256 encrypted**. |
| `tbl_AadharData` | `AadharNumber` | Stores live Aadhar API verification response: name, address, photo, geolocation. `AadharNumber` is **AES-256 encrypted**. |
| `tbl_PanData` | `PanNumber` | Stores PAN card verification data: name, father name, DOB. `PanNumber` is **AES-256 encrypted**. |
| `CustomerDocuments` | `Id` (auto) | Uploaded KYC documents per user (Aadhar, PAN, photo etc). Enforces one document per type per user via unique index. FK → `tbl_AppUsers`. |
| `BanklogoDetails1` | `BankCode` (auto) | Bank branding: `LogoBase64`, `LetterHeadBase64`, `EstdNo`, `RegNo`, `Address`. |

### Banking Operations Tables

| Table | Primary Key | Description |
|---|---|---|
| `SavingsAccountApplications` | `Id` (auto) | Savings account opening requests: `AccountType`, `Occupation`, `InitialDeposit`, `Status` (Pending/Approved/Rejected). FK → `tbl_AppUsers`. |
| `RDAccounts` | `RDAccountId` (auto) | Recurring Deposit accounts: `MonthlyAmount`, `DurationMonths`, `AnnualInterestRate`, `MaturityAmount`, `MaturityDate`, `Status` (Active/Closed). Unique `RDAccountNumber`. FK → `tbl_AppUsers`. |
| `FrdAccounts` | `FrdId` (auto) | Fixed Recurring Deposit accounts: similar to RD with additional `PrematureClosureReason`, `PenaltyDeducted`, `ClosedOn`. FK → `tbl_AppUsers`. |
| `LoanApplications` | `Id` (auto) | Loan requests: `LoanType`, `LoanAmount`, `TenureMonths`, `MonthlyIncome`, `EstimatedEMI`, `Status`. FK → `tbl_AppUsers`. |
| `FundTransactions` | *(in model)* | Full financial ledger: all fund transfer records with amounts, parties, and status. FK → `tbl_AppUsers`. |

### Utility & Membership Tables

| Table | Primary Key | Description |
|---|---|---|
| `MembershipApplications` | `Id` (auto) | Society membership application: `FullName`, `DOB`, `Address`, `Occupation`, `Status`. Supports up to 3 nominees via `MembershipNominees`. FK → `tbl_AppUsers`. |
| `MembershipNominees` | `Id` (auto) | Nominee details for membership (max 3 per application). Enforces unique `NomineeOrder` per application. FK → `MembershipApplications`. |
| `FastTagApplications` | `Id` (auto) | FASTag applications: `VehicleType`, `RegistrationNumber`, `OwnerName`, `InitialBalance`, `DeliveryAddress`, `Status`. FK → `tbl_AppUsers`. |
| `MobileRechargeOrders` | `Id` (auto) | Mobile recharge log: `MobileNumber`, `Operator`, `PlanDetails`, `Amount`, `Status` (Success). FK → `tbl_AppUsers`. |

### Database Indexes

| Index | Table | Purpose |
|---|---|---|
| `UQ_CustomerDocument_User_Type` | `CustomerDocuments` | Enforce one document per type per user |
| `IX_FastTagApplications_RegistrationNumber` | `FastTagApplications` | Fast lookup by vehicle reg. number |
| `IX_FastTagApplications_AppUserId_SubmittedAt` | `FastTagApplications` | Paginated listing (newest first) |
| `IX_RDAccounts_RDAccountNumber` (UNIQUE) | `RDAccounts` | Prevent duplicate account numbers |
| `UQ_MembershipNominee_Application_Order` | `MembershipNominees` | Prevent duplicate nominee slots |
| Standard FK indexes | All tables | AppUserId, CustomerId lookups |

---

## ⚙️ Core Technology & Compatibility

| Component | Technology |
|---|---|
| Framework | .NET 8.0 (C# 12) |
| Database | PostgreSQL (via Npgsql 8.x) |
| ORM | Entity Framework Core 8 (Code-First + Migrations) |
| API Docs | Swagger / OpenAPI (Swashbuckle) |
| SMS | GrowwSaaS SMS API |
| Encryption | AES-256 via custom EF Core Value Converters |
| Frontend | Static HTML/CSS/JS (Admin Dashboard) served from `wwwroot` |
| Hosting | IIS (via `web.config`) |

> **Compatibility Patch:** `Npgsql.EnableLegacyTimestampBehavior` is enabled in `Program.cs` to ensure seamless `DateTime` handling with PostgreSQL's `timestamptz` columns (avoids UTC-only enforcement of Npgsql v6+).

---

## 📡 API Endpoint Summary

| Module | Base Route | Key Endpoints |
|---|---|---|
| **Auth** | `/api/Auth` | `POST /send-otp`, `POST /register/complete`, `POST /register/set-pin`, `POST /login` |
| **Admin** | `/api/Admin` | `POST /login`, `GET /stats`, `GET /customers`, `POST /upload-excel` |
| **Customer Profile** | `/api/CustomerProfile` | `POST /submit`, `GET /{id}`, KYC form CRUD |
| **Membership** | `/api/MembershipApplication` | `POST /submit`, `GET /my`, `PUT /admin/review` |
| **Savings Account** | `/api/SavingsAccount` | `POST /apply`, `GET /my` |
| **RD Account** | `/api/RDAccount` | `POST /open`, `GET /my`, `POST /close` |
| **FRD Account** | `/api/FrdAccount` | `POST /open`, `GET /my`, `POST /premature-close` |
| **Loan** | `/api/LoanApplication` | `POST /apply`, `GET /my` |
| **Fund Transfer** | `/api/FundTransfer` | `POST /transfer`, `GET /history` |
| **FASTag** | `/api/FastTag` | `POST /apply`, `GET /my`, `PUT /admin/review` |
| **Mobile Recharge** | `/api/MobileRecharge` | `POST /recharge` |
| **Documents** | `/api/Document` | `POST /upload`, `GET /my` |

---

## 🛠️ Setup & Deployment

### Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [PostgreSQL 14+](https://www.postgresql.org/download/)
- Git

### Setup Steps

#### 1. Clone & Restore
```bash
git clone https://github.com/harshad56/sahakari-avs.git
cd sahakari-avs
dotnet restore
```

#### 2. Configure Database
Update `appsettings.json` with your PostgreSQL connection string and a **32-character** AES-256 encryption key:
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Database=sahkar_db;Username=postgres;Password=your_password"
  },
  "EncryptionSettings": {
    "EncryptionKey": "YOUR_32_CHARACTER_SECRET_KEY_HERE"
  }
}
```

> ⚠️ **Security Warning:** Never commit production credentials to the repository. Use environment variables or a secrets manager in production.

#### 3. Database Initialization
Run the provided `schema.sql` in your PostgreSQL instance to create all tables and indexes:
```bash
psql -U postgres -d sahkar_db -f schema.sql
```

Or using pgAdmin: open `schema.sql` and execute against your `sahkar_db` database.

**Incremental Patches (if upgrading):**
```bash
# Adds PIN column to tbl_AppUsers (required for PIN auth)
psql -U postgres -d sahkar_db -f add_pin_to_appusers.sql
```

#### 4. Run Application
```bash
dotnet run
```

API will be available at `http://localhost:5000`. Swagger docs at `http://localhost:5000/swagger`.

#### 5. IIS Deployment
```bash
dotnet publish -c Release -o ./publish
```
Copy the `publish/` folder to your IIS site directory. Ensure the `web.config` is present and the application pool uses **No Managed Code** (ASP.NET Core hosted model).

---

## 🔐 Security Architecture

### AES-256 Encryption at Rest
All sensitive PII fields are encrypted before being written to the database and decrypted on read, using EF Core **Value Converters** configured in `AppDbContext`:

| Entity | Encrypted Fields |
|---|---|
| `tbl_AadharData` | `AadharNumber` |
| `tbl_PanData` | `PanNumber` |
| `tbl_CustomerFullDetails` | `AadharNumber`, `PanNumber`, `OVDNumber_1`, `OVDNumber_2`, `OVDNumber_3`, `AddressProofNumber` |

### OTP Authentication Flow
1. Client calls `POST /api/Auth/send-otp` with mobile number.
2. Server generates OTP, saves to `tbl_MobileOTPLogin`, sends via GrowwSaaS SMS API.
3. Client calls `POST /api/Auth/register/complete` with OTP to verify.
4. Client calls `POST /api/Auth/register/set-pin` to set a 4-digit PIN.
5. Subsequent logins use `POST /api/Auth/login` with mobile + PIN.

---

## 📌 Usage Notes

- **Admin Access:** Login via `/api/Admin/login` with credentials (`userid-admin` / `Admin@123` for initial setup — **change immediately in production**).
- **Swagger UI:** Available at `/swagger` — use it to explore and test all endpoints.
- **Default Admin Seed:** The `admin` table is seeded with a default record via EF Core `HasData()`. Change the default password before deploying.
- **KYC Processing:** All Aadhar and PAN data submitted is encrypted before hitting the database, ensuring regulatory compliance.

---

## 🗂️ SQL Files Reference

| File | Purpose |
|---|---|
| `schema.sql` | Full schema — run this on a fresh PostgreSQL database to initialize all 15+ tables and indexes. |
| `migration_script.sql` | Incremental migration — run if upgrading from an earlier version of the schema. |
| `add_pin_to_appusers.sql` | Patch — adds 4-digit PIN support to `tbl_AppUsers` (required for PIN-based login). |

---

*Maintained by Harshad — Sahkar Cooperative Banking Platform*
