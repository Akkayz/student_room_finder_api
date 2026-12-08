# Student Room Finder API

Backend RESTful API and real-time messaging service for **Student Room Finder** — a web platform that connects students with room landlords while providing moderation, reporting, and analytics tools for staff and administrators.

> **Frontend Repository:** [student_room_finder_client](https://github.com/Akkayz/student_room_finder_client) (Angular 20)

---

## Tech Stack

- **Runtime & Framework:** C#, ASP.NET Core (.NET 9), OpenAPI
- **Database & ORM:** PostgreSQL, Entity Framework Core 9 (`Npgsql`)
- **Authentication & Security:** JWT (HttpOnly cookie & Bearer token), Google OAuth 2.0, BCrypt, Policy-based RBAC
- **Real-Time Communication:** ASP.NET Core SignalR
- **External Integrations:** PayOS (online payments & webhooks), Google Gemini API (AI assistant), Cloudinary (media storage), OpenStreetMap Nominatim (geocoding)
- **Operations & Utilities:** Serilog (daily rolling logs), Hosted `BackgroundService` workers, EPPlus (Excel report exports)

---

## Key Features

- **Authentication & Policy-Based RBAC**
  - Email/password registration and login with BCrypt password hashing and JWT issued via HttpOnly cookies (with Bearer header fallback and SignalR WebSocket token support).
  - Google OAuth 2.0 sign-in and account linking.
  - Custom `RoleRequirementHandler` policies separating **User**, **Staff**, and **Admin** permissions.

- **Room Listings & Map Search**
  - Full listing lifecycle (draft, pending approval, published, rejected, expired, soft delete/restore) with multi-image uploads via Cloudinary.
  - Filtering by location (Vietnam provinces/wards), price range, area, category, and map coordinates geocoded via Nominatim.
  - Favorites, comments, ratings/reviews, view history, and user/listing violation reports.

- **Real-Time Messaging**
  - 1-on-1 conversations between students and landlords backed by SignalR (`ChatHub` at `/hubs/chat`) with conversation groups and live typing indicators.

- **AI Room-Search Assistant**
  - Conversational search powered by Google Gemini API with function calling (`search_listings`, `semantic_search`) querying PostgreSQL listings and maintaining persistent chat sessions.

- **Internal Wallet, VIP Packages & PayOS Payments**
  - Online wallet top-ups via PayOS with HMAC-SHA256 webhook signature verification and transactional idempotent balance updates.
  - VIP subscription tiers granting higher listing quotas, priority placement, and auto-approval perks.

- **Background Workers, Auditing & Analytics**
  - `ListingExpirationService`: runs hourly to expire overdue listings and notify owners before expiration.
  - `TransactionCleanupService`: periodically reconciles stale pending deposits against PayOS and cancels timed-out payment links.
  - System and wallet audit logging (capturing actor, old/new JSON snapshots, IP address, and User-Agent), dashboard statistics, and Excel report exports via EPPlus.

---

## Project Structure

```text
student_room_finder_api/
├── Authorization/        # Custom RBAC policies and RoleRequirementHandler
├── Controllers/          # 20 RESTful API controllers (Auth, Listings, Chat, Payment, Admin, etc.)
├── Data/                 # ApplicationDbContext (27 entities) and Vietnam location seed data
├── DTOs/                 # Request and response data transfer objects
├── Hubs/                 # SignalR ChatHub (/hubs/chat)
├── Migrations/           # EF Core migrations
├── Models/               # Domain entities
├── Scripts/              # Utility commands (e.g., batch geocoding existing listings)
├── Services/             # Business logic, integrations (PayOS, Gemini, Cloudinary, Nominatim), and BackgroundServices
└── Program.cs            # DI container, auth/CORS/Serilog configuration, and startup pipeline
```

---

## API Modules Overview

| Route Prefix | Description |
| --- | --- |
| `/api/auth`, `/api/googleauth` | Registration, login, logout, JWT cookie auth, and Google OAuth 2.0 |
| `/api/listings`, `/api/categories` | Room listing CRUD, search/filtering, location data, and categories |
| `/api/conversations`, `/api/messages`, `/api/chat` | Messaging REST endpoints (paired with SignalR `/hubs/chat`) |
| `/api/aichat` | Gemini-powered AI room-search sessions and messages |
| `/api/wallet`, `/api/payment`, `/api/vip` | Wallet balance/transactions, PayOS checkout/webhooks, and VIP subscriptions |
| `/api/favorites`, `/api/comments`, `/api/notifications` | User engagement, comments, and in-app notifications |
| `/api/upload`, `/api/cloudinary` | Image uploads and Cloudinary media management |
| `/api/users`, `/api/staff`, `/api/admin`, `/api/statistics` | Profiles, moderation workflows, audit logs, dashboard stats, and Excel exports |

---

## Getting Started

### Prerequisites

- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- [PostgreSQL](https://www.postgresql.org/) 15+

### 1. Clone the repository

```bash
git clone https://github.com/Akkayz/student_room_finder_api.git
cd student_room_finder_api
```

### 2. Configure application settings

Update your PostgreSQL connection string and service credentials in `appsettings.json` (or override secrets in `appsettings.Secrets.json`, which is ignored by Git).

Copy the secrets template:

```bash
cp appsettings.Secrets.example.json appsettings.Secrets.json
```

Example configuration structure:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Database=student-room-finder;Username=postgres;Password=your-password"
  },
  "JwtSettings": {
    "SecretKey": "your-secret-key-at-least-32-characters-long",
    "Issuer": "StudentRoomFinder",
    "Audience": "StudentRoomFinder",
    "ExpiryMinutes": 10080
  },
  "GoogleOAuth": {
    "ClientId": "your-google-client-id",
    "ClientSecret": "your-google-client-secret"
  },
  "Cloudinary": {
    "CloudName": "your-cloud-name",
    "ApiKey": "your-cloudinary-api-key",
    "ApiSecret": "your-cloudinary-api-secret"
  },
  "Gemini": {
    "ApiKey": "your-gemini-api-key",
    "Model": "gemini-2.5-flash"
  },
  "PayOS": {
    "ClientId": "your-payos-client-id",
    "ApiKey": "your-payos-api-key",
    "ChecksumKey": "your-payos-checksum-key",
    "ReturnUrl": "http://localhost:4200/payment/success",
    "CancelUrl": "http://localhost:4200/payment/cancel"
  }
}
```

### 3. Run the API

```bash
dotnet restore
dotnet run
```

On startup, the API automatically ensures the database schema and AI chat tables exist.

- **HTTP:** `http://localhost:5103`
- **HTTPS:** `https://localhost:7046`
- **SignalR Hub:** `http://localhost:5103/hubs/chat`
- **CORS:** Pre-configured for the Angular client at `http://localhost:4200`

### Optional CLI Utility

To batch-geocode existing listings without coordinates:

```bash
dotnet run -- geocode-listings
```

---

## Related Repository

- **Frontend (Angular 20):** https://github.com/Akkayz/student_room_finder_client

## Author

**Nguyen Hung** — [GitHub (@Akkayz)](https://github.com/Akkayz)
