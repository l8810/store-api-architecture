# Project Instructions for AI Assistants

This is a **Chinese Auction (Lottery Gift) System** — a full-stack web application built for an architecture course.

> **Note:** Detailed documentation for Controllers and Repositories lives in separate files to conserve tokens:
> - [`controllers-instructions.md`](controllers-instructions.md) — All API endpoints, auth rules, request/response shapes
> - [`repositories-instructions.md`](repositories-instructions.md) — Data access layer, EF Core queries, DB relationships

---

## Tech Stack

| Layer | Technology |
|---|---|
| Frontend | Angular 21, TypeScript, PrimeNG 21, RxJS, PrimeFlex |
| Backend | ASP.NET Core 8, C# (.NET 8) |
| Database | SQL Server (LocalDB), Entity Framework Core 9 |
| Auth | JWT Bearer tokens |
| Email | MailKit + MimeKit (Gmail SMTP) |
| Logging | Serilog (Console + daily rolling file) |
| Testing | NUnit / xUnit (backend), Jasmine/Karma (frontend) |

---

## Architecture

The backend follows a strict **4-layer architecture**:

```
HTTP Request
    ↓
Controller          — receives request, validates input, calls service
    ↓
Service (Business)  — business logic, orchestrates calls to repositories
    ↓
Repository          — data access only, uses EF Core DbContext
    ↓
Database (SQL Server / LoteryDB)
```

**Rules:**
- Controllers never access the DbContext directly.
- Services contain business logic; repositories contain only EF Core queries.
- All layers communicate through interfaces (e.g. `IGiftService`, `IGiftRepository`).
- DTOs are used at the controller boundary — domain models are never returned directly to the client.

---

## Project Layout

```
/
├── client/client/          Angular 21 frontend
│   └── src/app/
│       ├── components/     UI components (admin/, auth/, gifts/, cart/, etc.)
│       ├── services/       HTTP services (one per domain entity)
│       ├── models/         TypeScript interfaces
│       └── app.routes.ts   Route definitions
│
└── server/StoreApi/
    └── StoreApi/
        ├── Controllers/    REST API controllers
        ├── Services/       Business logic (interface + implementation pairs)
        ├── Repositories/   Data access (interface + implementation pairs)
        ├── Models/         EF Core entity models
        ├── DTOs/           Data Transfer Objects
        ├── Data/           StoreContextDB (DbContext)
        ├── Migrations/     EF Core migrations
        └── Program.cs      App entry point, DI registration, middleware
```

---

## Domain Entities

| Entity | Key Fields | Notes |
|---|---|---|
| `User` | Id, Name, Email, PasswordHash, Role, ResetToken, ResetTokenExpiry | Role: `1` = User, `2` = Manager |
| `Gift` | Id, Name, Price, DonorId, CategoryId, Picture, WinnerId | WinnerId is set after lottery draw |
| `Category` | Id, Name, Gifts | — |
| `Donor` | Id, Name, Email, Phone, Address, Gifts | — |
| `Order` | Id, UserId, OrderDate, ListOrder | ListOrder = list of ProductPurchased |
| `ProductCart` | Id, GiftId, UserId, Count | Temporary cart items |
| `ProductPurchased` | Id, GiftId, OrderId, Quantity | Items in a finalized order |

### Entity Relationships

```
User        ──(1:many)──► ProductCart
User        ──(1:many)──► Order
Order       ──(1:many)──► ProductPurchased
ProductPurchased ──(many:1)──► Gift
ProductCart      ──(many:1)──► Gift
Gift        ──(many:1)──► Category   (restrict delete)
Gift        ──(many:1)──► Donor      (restrict delete)
Gift.WinnerId ──(nullable FK)──► User
```

Cascade delete: User deleted → ProductCart and Orders deleted.

---

## DTOs (Data Transfer Objects)

DTOs are defined in the `DTOs/` folder. Never expose EF Core models directly in API responses.

| DTO File | Contains |
|---|---|
| `AuthDto.cs` | `LoginRequestDTO`, `LoginResponseDTO`, `ForgotPasswordDTO`, `ResetPasswordDTO` |
| `UserDto.cs` | `UserCreateDTO`, `UserResponseDTO`, `UserWinerDTO` (Id, Name, Email — returned from lottery) |
| `GiftDto.cs` | `GiftDto`, `CreateGiftDto`, `GiftDtoWithCategoryAndDonor` |
| `CartDto.cs` | `CartDto` |
| `OrderDto.cs` | `OrderDto` |
| `DonorDto.cs` | `DonorDto`, `CreateDonorDto` |
| `CategoryDto.cs` | `CategoryDto`, `CreateCategoryDto` |
| `ProductPurchasedDto.cs` | `ProductPurchasedDto` |
| `NotifyWinnerDto.cs` | `NotifyWinnerDto` |
| `WinnerDetailsDto.cs` | `WinnerDetailsDto` |

---

## Services (Business Logic Layer)

Each service has an interface and an implementation. Registered as **Scoped** in `Program.cs`.

| Interface | Responsibility |
|---|---|
| `IAuthService` / `IUserService` | Login, register, JWT generation, password reset, BCrypt hashing |
| `IGiftService` | Gift CRUD, filtering, search, lottery draw logic |
| `ICartService` | Cart read/add/remove |
| `IOrderService` | Order creation and retrieval |
| `ICategoryService` | Category CRUD |
| `IDonorService` | Donor CRUD |
| `IEmailService` | Send winner notification email, send password reset email (Gmail SMTP via MailKit) |
| `ITokenService` | Generate JWT tokens with role claims |

**Lottery draw** (`LotteryForGiftAsync`): randomly selects a winner from users who purchased the gift via `ProductPurchased`; sets `Gift.WinnerId`; triggers winner email notification.

---

## Frontend Services

Angular services live in `client/client/src/app/services/`. Each makes HTTP calls to the backend API.

| Service | Endpoints Used |
|---|---|
| `auth.service.ts` | `/api/auth/login`, `/register`, `/forgot-password`, `/reset-password` |
| `gift-list.service.ts` | `/api/gift` (admin CRUD + lottery) |
| `gifts.service.ts` | `/api/gift` (browsing, filtering, search) |
| `cart.service.ts` | `/api/cart` |
| `orders-list.service.ts` | `/api/order` |
| `category-list.service.ts` | `/api/category` |
| `donor-list.service.ts` | `/api/donor` |
| `file-upload.service.ts` | `/api/fileupload` |
| `admin.service.ts` | Admin-specific aggregations |

**Auth state** is managed in `auth.service.ts` using RxJS `BehaviorSubject`s: `loggedIn$`, `role$`, `user$`. JWT is stored in `localStorage`.

**HTTP Interceptor**: automatically attaches `Authorization: Bearer <token>` header to all outgoing requests.

**Base URL**: `http://localhost:5186` (configured in `src/app/enviorments/enviorment.ts`).

---

## Angular Routing (`app.routes.ts`)

Key routes (approximate):
- `/` → Home
- `/login`, `/register`, `/reset-password` → Auth
- `/gifts` → Gift catalog
- `/cart` → Shopping cart
- `/my-orders` → User order history
- `/admin` → Admin layout (guards: role = Manager)
  - `/admin/dashboard`
  - `/admin/gifts`
  - `/admin/donors`
  - `/admin/orders`

---

## Authentication & Authorization

- **JWT** tokens are issued on login and expire after **60 minutes**.
- Token contains claims: `userId`, `email`, `role`.
- Backend uses `[Authorize]` attribute; admin-only endpoints check `role == "2"` (Manager).
- Password reset uses a one-time token stored on the `User` entity with an expiry timestamp.
- Passwords are hashed with **BCrypt**.

---

## Configuration (`appsettings.json`)

| Setting | Value / Note |
|---|---|
| Connection String | LocalDB `(localdb)\\MSSQLLocalDB`, database `LoteryDB` |
| JWT SecretKey | In appsettings (move to secrets in production) |
| JWT Expiry | 60 minutes |
| Email Provider | Gmail SMTP (credentials in appsettings) |
| CORS Origin | `http://localhost:4200` only |
| Rate Limiting | 100 requests / minute |
| Log output | Console + `Logs/` folder (daily rolling) |

---

## Coding Conventions

- **C# naming**: PascalCase for classes/methods, camelCase for locals. Async methods end in `Async`.
- **Angular naming**: kebab-case for files, PascalCase for classes, camelCase for properties.
- All backend service and repository pairs must have a matching **interface**.
- Register new services/repositories in `Program.cs` as Scoped.
- Add EF Core migrations for any model change: `dotnet ef migrations add <Name>`.
- Never bypass the service layer from a controller to call a repository directly.
- Serilog is the only logger — use `ILogger<T>` injected via DI, not `Console.Write`.
