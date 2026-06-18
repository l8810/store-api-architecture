# Microservices Architecture — Theoretical Decomposition

> This document describes a theoretical migration path from the current monolithic Chinese Auction system to a Microservices Architecture. No code changes are required — this is a planning and learning artifact.

---

## 1. Introduction

The current system is a **monolith**: a single ASP.NET Core API that handles authentication, gift management, cart, orders, lottery draws, and email notifications — all in one deployable unit sharing a single SQL Server database.

**The goal of moving to microservices** is to improve:

- **Scalability** — each service can be scaled independently. For example, during a lottery event the Lottery Service can be scaled up without touching the rest of the system.
- **Fault isolation** — a failure in the Notification Service (e.g., email provider is down) will not bring down the Gift Catalog or Cart.
- **Independent deployability** — teams can update and deploy the Auth Service without redeploying the entire application.
- **Technology flexibility** — each service can use the database engine and language best suited to its domain.

The trade-off is significantly higher operational complexity: each service needs its own deployment, health checks, and inter-service communication strategy.

---

## 2. Proposed Microservices Breakdown

### 2.1 Auth & User Service

**Responsibility:** Everything related to identity.

| Concern | Details |
|---|---|
| User registration & login | Issues JWT tokens |
| Role management | User (1) vs. Manager (2) |
| Password reset flow | Generates and validates reset tokens |
| User profile reads/updates | Name, email |

**Owns:** Users table, reset tokens.  
**Exposes:** REST endpoints — `POST /login`, `POST /register`, `POST /forgot-password`, `POST /reset-password`, `GET /users/{id}`, `PUT /users/{id}`.  
**Consumed by:** All other services validate JWT tokens issued by this service (via a shared JWT secret or a public key).

---

### 2.2 Gift & Catalog Service

**Responsibility:** The product catalog — gifts, categories, and donors.

| Concern | Details |
|---|---|
| Gift CRUD | Create, read, update, delete gifts |
| Category management | Create/update/delete categories |
| Donor management | Create/update/delete donors |
| Gift filtering & search | By donor name, category, name, purchase count |
| Gift image handling | File uploads stored per-service |
| Winner field | `Gift.WinnerId` updated by the Lottery Service via an event |

**Owns:** Gifts table, Categories table, Donors table.  
**Exposes:** REST endpoints — `GET /gifts`, `POST /gifts`, `PUT /gifts/{id}`, `DELETE /gifts/{id}`, `GET /gifts/search`, `GET /gifts/category/{id}`, etc.  
**Consumed by:** Cart & Order Service (to validate gift existence before adding to cart), Lottery Service (to load gift participants).

---

### 2.3 Cart & Order Service

**Responsibility:** Temporary baskets and finalized purchase orders.

| Concern | Details |
|---|---|
| Cart management | Add, view, and remove items from a user's cart |
| Checkout / order creation | Convert a cart into a persisted Order with ProductPurchased records |
| Order history | Retrieve all orders (admin) or per-user orders |

**Owns:** ProductCart table, Orders table, ProductPurchased table.  
**Exposes:** REST endpoints — `GET /cart`, `POST /cart`, `DELETE /cart/{id}`, `GET /orders`, `POST /orders/checkout`.  
**Depends on:**
- Auth & User Service — to resolve `userId` from the JWT.
- Gift & Catalog Service — to verify the gift exists and retrieve its price before checkout (synchronous REST call).

---

### 2.4 Lottery & Winner Service

**Responsibility:** The core lottery draw logic, isolated so it can be audited, replayed, or scaled independently.

| Concern | Details |
|---|---|
| Lottery draw | Selects a weighted random winner from `ProductPurchased` records |
| Winner persistence | Stores draw results and winner history |
| Triggering notifications | Publishes a `WinnerSelected` event after the draw |

**Owns:** A dedicated Winners / DrawHistory table (read-only copy of relevant purchase data, or queried via the Cart & Order Service).  
**Exposes:** REST endpoint — `POST /lottery/{giftId}/draw` (admin only).  
**After draw:**
1. Calls the Gift & Catalog Service (`PATCH /gifts/{id}/winner`) to record `WinnerId` — synchronous REST.
2. Publishes a `WinnerSelected` event to the **Event Bus** (see Section 3) — the Notification Service consumes this event asynchronously.

**Weighted draw rule (same as current monolith):** Each `ProductPurchased.Count` (tickets bought) gives the user that many entries in the draw pool.

---

### 2.5 Notification Service

**Responsibility:** All outbound communication — email and (in future) SMS or push notifications. Intentionally kept async so a slow email provider never blocks the user-facing request.

| Concern | Details |
|---|---|
| Winner notification email | Rich HTML email sent to the gift winner |
| Password reset email | Triggered by Auth & User Service |
| Future notifications | Order confirmation, admin alerts |

**Owns:** No domain database. Optionally maintains an `EmailLog` table for auditing sent messages.  
**Consumes events from the Event Bus:**
- `WinnerSelected` → sends winner notification email (from Lottery Service).
- `PasswordResetRequested` → sends reset email (from Auth Service).

**Does not expose public REST endpoints** — it only listens to events. This ensures email failures are fully decoupled from the business flow.

---

## 3. Data Management

### Database-per-Service Pattern

Each microservice owns its own **isolated database**. No service is allowed to directly query another service's database.

| Service | Database |
|---|---|
| Auth & User Service | `AuthDB` (Users, ResetTokens) |
| Gift & Catalog Service | `CatalogDB` (Gifts, Categories, Donors) |
| Cart & Order Service | `OrderDB` (ProductCart, Orders, ProductPurchased) |
| Lottery & Winner Service | `LotteryDB` (Winners, DrawHistory) |
| Notification Service | `NotificationDB` (EmailLog — optional) |

**Why:** Loose coupling between services. A schema change in `CatalogDB` cannot break the `OrderDB`. Each team can evolve their data model independently.

**Trade-off:** Joins across service boundaries are not possible at the database level. Cross-service data must be assembled at the application layer by making API calls or by using read-model projections.

---

### Inter-Service Communication

Two patterns are used depending on whether the call is synchronous or asynchronous:

#### Synchronous — REST APIs

Used when a service needs an immediate response before it can continue.

| Example | Caller | Called |
|---|---|---|
| Validate gift exists before adding to cart | Cart & Order Service | Gift & Catalog Service |
| Set `WinnerId` on a gift after draw | Lottery Service | Gift & Catalog Service |
| Resolve user info for order confirmation | Cart & Order Service | Auth & User Service |

#### Asynchronous — Event Bus (e.g., RabbitMQ / Azure Service Bus)

Used for "fire and forget" operations where the caller should not wait for the result.

| Event | Published by | Consumed by |
|---|---|---|
| `WinnerSelected` | Lottery Service | Notification Service |
| `PasswordResetRequested` | Auth & User Service | Notification Service |
| `OrderPlaced` *(future)* | Cart & Order Service | Notification Service |

**Why async for notifications:** If the email provider is slow or down, the lottery draw response still returns immediately to the admin. The Notification Service retries delivery independently.

---

## 4. Architecture Diagram (Conceptual)

```
                         ┌─────────────────────┐
                         │   Angular Frontend   │
                         └────────┬────────────┘
                                  │ HTTPS / REST
                    ┌─────────────▼────────────────┐
                    │         API Gateway           │
                    │  (routing + JWT validation)   │
                    └──┬──────┬──────┬──────┬──────┘
                       │      │      │      │
              ┌────────▼─┐ ┌──▼───┐ ┌▼─────┴──┐ ┌──▼──────────┐
              │ Auth &   │ │Gift &│ │Cart &   │ │ Lottery &   │
              │ User Svc │ │Catlog│ │Order Svc│ │ Winner Svc  │
              └────┬─────┘ └──┬───┘ └────┬────┘ └──────┬──────┘
                   │          │           │              │
              ┌────▼──┐  ┌────▼──┐  ┌────▼──┐     ┌────▼──┐
              │AuthDB │  │CatalogDB  │OrderDB│     │LottDB │
              └───────┘  └───────┘  └───────┘     └───────┘
                                                        │
                                              ┌─────────▼──────────┐
                                              │   Event Bus         │
                                              │  (RabbitMQ / ASB)  │
                                              └─────────┬──────────┘
                                                        │  WinnerSelected event
                                              ┌─────────▼──────────┐
                                              │  Notification Svc  │
                                              │  (email / SMTP)    │
                                              └────────────────────┘
```

---

## 5. Migration Path (Theoretical)

If this system were to be migrated in practice, the recommended order is:

1. **Extract Notification Service first** — it has no inbound dependencies; extracting it introduces the Event Bus without touching any business logic.
2. **Extract Auth & User Service** — JWT issuance is a clean boundary; other services just validate the token.
3. **Extract Gift & Catalog Service** — the catalog is relatively static and read-heavy; good candidate for independent scaling.
4. **Extract Lottery & Winner Service** — depends on the catalog and orders, so extract after those are stable.
5. **Extract Cart & Order Service last** — most coupled to the others; migrate once all upstream services expose stable APIs.

Each extraction follows the **Strangler Fig pattern**: route traffic to the new service gradually while the monolith still handles the rest, until the monolith slice is fully replaced.
