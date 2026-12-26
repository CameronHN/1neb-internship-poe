# Ostentans Resume Creator

> ## Quick links
>
> - [Overview](#overview)
>
> - [Purpose](#purpose)
>
> - [Technologies and Tools](#technologies-and-tools)
>
> - [Database Schema](#database-schema)
>
> - [Configuration and Setup](#configuration-and-setup)
>
> - [Project Structure](#project-structure)
>
> - [Diagrams](#diagrams)

## Overview

**Ostentans** (Latin for "showing off") is a **resume management system** built with .NET 10 and Entity Framework Core, designed to create, manage, and generate professional resumes.

## Purpose

This application serves as a **portfolio of evidence** for the **1Nebula Software Developer Internship program** showcasing:

- **Clean architecture** using the [Onion Architecture](#architecture) while following **SOLID principles**
- **RESTful API** development with ASP.NET Core
- **Code-first** approach with EF Core
- **Identity Management** with ASP.NET Core Identity
- **PDF Generation** capabilities using [QuestPDF](https://www.questpdf.com/)

## Technologies and Tools

### Backend Framework

- **.NET 10.0** - Core framework
- **ASP.NET Core Web API** - RESTful API development
- **Entity Framework Core** - ORM for database operations
- **ASP.NET Core Identity** - Authentication and authorisation

### Database

- **SQL Server** - Primary database engine
- **Entity Framework Migrations** - Database schema management

### Additional Libraries

- **QuestPDF** - PDF generation ([Community License](https://www.questpdf.com/license/))
- **Swagger/OpenAPI** - API documentation

### API Tools

- **Bruno (Bru files)** - API testing and documentation

### Architecture Pattern

- **Clean Architecture** with distinct layers:
  - `Portfolio.Core` - Domain entities, DTOs, exceptions and the repository and service interfaces
  - `Portfolio.Application` - Application services (business logic) and PDF generation
  - `Portfolio.Infrastructure` - Data access
  - `Portfolio.WebApi` - API controllers
  - `Portfolio.Tests` - Unit and integration tests (xUnit, see [Running the Tests](#running-the-tests))

## Database Schema

The application uses **SQL Server** with the following main entities:

- **ApplicationUser** - User management with Identity
- **Experience** - Work experience
- **ExperienceResponsibility** - Work experience responsibilities
- **Education** - Educational background
- **Skill** - Technical and soft skills with proficiency levels
- **Certification** - Professional certifications
- **ProfessionalLink** - Professional and social media links (a link type and a URL)
- **ProfessionalSummary** - Resume summary/objective
- **Title** - Resume titles/headings
- **SavedResume** - Saved resume data

It also has the ASP.NET Core Identity tables and **DataProtectionKeys**, the keys that encrypt the login cookie.

## Configuration and Setup

### Prerequisites

Before running the application, ensure you have:

1. **.NET 10.0 SDK** installed

   ```
   # Verify installation by running the following command in your cmd
   dotnet --version
   ```

2. **SQL Server** ([Express LocalDb](https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/sql-server-express-localdb?view=sql-server-ver16) should be sufficient)

   - Ensure you have a local database instance called MSSQLLocalDb created
     - Use the command `sqllocaldb info` to view your instances
   - [SQL Server Management Studio](https://learn.microsoft.com/en-us/ssms/install/install) (recommended)

3. [**Visual Studio 2026**](https://visualstudio.microsoft.com/) (Visual Studio 2022 cannot build .NET 10 projects), or [**VS Code**](https://code.visualstudio.com/) with C# and C# Dev Kit extensions

4. [**Docker Desktop**](https://www.docker.com/products/docker-desktop/) (only needed to run the integration tests). It must be running before you run `dotnet test`.

### Environment Configuration

1. **Clone the repository:**

   ```
   git clone https://github.com/CameronHN/1neb-internship-poe.git
   cd 1neb-internship-poe
   ```

2. **Configure Database Connection:**

   Verify (or update if using a different database instance) `appsettings.json` in the `Portfolio` project:

   ```
   {
     "ConnectionStrings": {
       "DefaultConnection": "Server=(localdb)\\MSSQLLocalDb;Database=ProjectDb;Trusted_Connection=True;"
     }
   }
   ```

3. **Install Dependencies:**

   ```
   dotnet restore
   ```

4. **Apply Database Migrations (optional):**

   The API applies pending migrations automatically every time it starts, so you can skip this step. To create or update the database without starting the API, use the EF Core CLI. It must be version 10 to match the project:

   ```
   # Install the EF Core CLI once (or update it with: dotnet tool update --global dotnet-ef)
   dotnet tool install --global dotnet-ef

   # From the root directory
   dotnet ef database update --project Infrastructure --startup-project Portfolio
   ```

   ```
   # If unsuccessful
   # Use Visual Studio and the Package Manager Console
   # Tools > NuGet Package Manager > Package Manager Console
   # From the dropdown for Default project, select Portfolio.Infrastructure
   update-database
   ```

5. **Build the Solution:**
   ```
   dotnet build
   ```

### Running the Application

1. **Start the API:**

   ```bash
   cd Portfolio
   dotnet run
   ```

2. **Access the Application:**

   - **API Base URL:** `https://localhost:7165` or `http://localhost:5077`
   - **Swagger Documentation:** `https://localhost:7165/swagger`

3. **CORS Configuration:**

   In Development, the application accepts requests from these origins, listed under `Cors:AllowedOrigins` in `appsettings.Development.json`:

   - `http://localhost:5173` ([Vite/React frontend](https://github.com/CameronHN/1neb-internship-poe-frontend))
   - `http://localhost:3000`

   Other environments allow no origins until you set them (see [Deployment Settings](#deployment-settings)).

### Database Seeding

The application includes automatic database seeding with initial data. This runs automatically on startup through the `DbInitialiser` service. This is deterministic and will not automatically reseed every time the application is run.

Seeding only happens in the `Development` environment, or when `Database:SeedOnStartup` is `true`, so other environments never get fake accounts. Pending migrations are applied on startup in every environment.

### Deployment Settings

Set these for the environment you deploy to, in its `appsettings.{Environment}.json` or as environment variables (`__` separates the levels, and lists are numbered from 0):

| Setting | Environment variable | What to set |
| --- | --- | --- |
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` | The SQL Server connection string. |
| `Cors:AllowedOrigins` | `Cors__AllowedOrigins__0` | The frontend's origin, for example `https://resume.example.com`. Not needed when the frontend and API share an origin. |
| `Auth:CookieSameSite` | `Auth__CookieSameSite` | `None` if the frontend and API are on unrelated domains. Otherwise keep the default, `Lax`. |
| `ReverseProxy:TrustedProxies` | `ReverseProxy__TrustedProxies__0` | The IP address (`10.0.0.5`) or CIDR range (`10.0.0.0/24`) of every reverse proxy or load balancer in front of the API. |

- **HTTPS is required**, because the login cookie is only sent over HTTPS.
- **Reverse proxies:** without `ReverseProxy:TrustedProxies`, the API sees every visitor as the proxy, so they all share one login limit and one demo quota. List only your own proxies, because the API believes the client address they report. An invalid value stops the API from starting.
- **Proxies without a fixed address:** some platforms, such as Azure App Service, don't give their proxy a known address. Leave the list empty there and set the environment variable `ASPNETCORE_FORWARDEDHEADERS_ENABLED` to `true` instead. This trusts the last proxy whatever its address, so only use it when the API can't be reached except through the platform's proxy.
- **Login cookie keys** are kept in the `DataProtectionKeys` table, so logins survive a restart and work across several servers. They are not encrypted there: anyone who can read the table can forge a login, so restrict access to the database and its backups.

### API Testing

Use the included **Bruno (.bru)** files for API testing:

- Located in `Portfolio.WebApi/` folders
- Test authentication, CRUD operations, and resume generation
- Import into Bruno API client for interactive testing

### Running the Tests

The test project is `Tests/Portfolio.Tests.csproj`, and it is part of `Portfolio.sln`.

- **All tests** (requires Docker Desktop to be running):

  ```
  dotnet test Portfolio.sln
  ```

- **Unit tests only** (no Docker or database needed):

  ```
  dotnet test Portfolio.sln --filter "FullyQualifiedName~UnitTests"
  ```

The integration tests start a temporary SQL Server 2022 container with Testcontainers. They never use `ProjectDb`, and the container is removed after the run. The first run is slower while the SQL Server image downloads.

- `Tests/UnitTests/`: service and middleware tests with mocks
- `Tests/IntegrationTests/`: repository ownership, dependency injection, authorization and the resume API, run against the real application
- `Tests/Common/`: shared test setup

CI (`.github/workflows/ci.yml`) runs a vulnerable-package check, the build and all the tests on every pull request and push to `main`. `.github/workflows/vulnerability-scan.yml` checks `main`'s NuGet packages for known vulnerabilities every four hours.

## Project Structure

```
├── Portfolio/              # Web API project (Startup)
├── Core/                   # Domain layer (Entities, DTOs, Contracts)
├── Application/            # Application layer (Services, Business logic)
├── Infrastructure/         # Data layer (DbContext, Repositories)
├── Tests/                  # Unit and integration tests (xUnit, Testcontainers)
└── Portfolio.WebApi/       # Bruno API test files
```

## Diagrams

### Architecture

![Onion Architecture diagram](/POE_OArch_Diagram.png "Onion Architecture diagram")

### Database

```mermaid
erDiagram
    User {
        GUID Id PK
        VARCHAR(100) FirstName
        VARCHAR(100) LastName
        NVARCHAR(MAX) PhoneNumber
        NVARCHAR(256) Email
    }

    ProfessionalLink {
        GUID Id PK
        VARCHAR(100) LinkType
        VARCHAR(100) Link
        GUID UserId FK
    }

    SavedResume {
        GUID Id PK
        VARCHAR(200) Name
        NVARCHAR(MAX) Data
        VARCHAR(100) TemplateType
        DATETIME2(7) CreatedAt
        GUID UserId FK
    }

    ProfessionalSummary {
        GUID Id PK
        VARCHAR(200) Summary
        GUID UserId FK
    }

    Title {
        GUID Id PK
        VARCHAR(100) ResumeTitle
        GUID UserId FK
    }

    Skill {
        GUID Id PK
        VARCHAR(100) SkillName
        VARCHAR(100) ProficiencyLevel
        GUID UserId FK
    }

    Certification {
        GUID Id PK
        VARCHAR(100) CertificationName
        VARCHAR(100) IssuingOrganisation
        VARCHAR(100) CredentialUrl
        DATE IssuedDate
        DATE ExpiryDate
        GUID UserId FK
    }

    Experience {
        GUID Id PK
        VARCHAR(100) JobTitle
        VARCHAR(100) CompanyName
        DATE StartDate
        DATE EndDate
        GUID UserId FK
    }

    ExperienceResponsibility {
        GUID Id PK
        VARCHAR(255) Responsibility
        GUID ExperienceId FK
    }

    Education {
        GUID Id PK
        VARCHAR(100) InstitutionName
        VARCHAR(100) Qualification
        DATE StartDate
        DATE EndDate
        VARCHAR(100) Major
        VARCHAR(100) Achievement
        GUID UserId FK
    }

    DataProtectionKeys {
        INT Id PK
        NVARCHAR(MAX) FriendlyName
        NVARCHAR(MAX) Xml
    }

    User ||--o{ ProfessionalLink : "has"
    User ||--o{ SavedResume : "creates"
    User ||--o{ ProfessionalSummary : "has"
    User ||--o{ Title : "has"
    User ||--o{ Skill : "has"
    User ||--o{ Certification : "has"
    User ||--o{ Experience : "has"
    User ||--o{ Education : "has"
    Experience ||--o{ ExperienceResponsibility : "contains"
```

Link to Lucidchart with ERD explaining the reasons for the diagram's design: [Link](https://lucid.app/documents/embedded/2edd52d2-97af-4fc6-89e5-b229b23abee1)
