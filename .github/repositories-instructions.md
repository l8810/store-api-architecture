# Repositories — Detailed Reference

> Part of the AI instructions for this project. See [`instructions.md`](instructions.md) for architecture overview.

All repositories are in `server/StoreApi/StoreApi/Repositories/`.

Repositories follow these rules:
- Each repository has a matching interface (e.g., `IGiftRepository` / `GiftRepository`).
- Access the database only through `StoreContextDB` (EF Core `DbContext`), injected via constructor.
- No business logic — only data access (queries, inserts, updates, deletes).
- All methods are `async` and return `Task<T>`.
- Registered as **Scoped** in `Program.cs`.

---

## DbContext — `StoreContextDB`

**File:** `Data/StoreContextDB.cs`

### DbSets

```csharp
DbSet<User>              Users
DbSet<Gift>              Gifts
DbSet<Category>          Categories
DbSet<Donor>             Donors
DbSet<Order>             Orders
DbSet<ProductCart>       ProductCarts
DbSet<ProductPurchased>  ProductPurchaseds
```

### Relationship Configuration (`OnModelCreating`)

| Relationship | Behavior |
|---|---|
| User → ProductCart (1:many) | Cascade delete — deleting a user removes their cart items |
| User → Order (1:many) | Cascade delete — deleting a user removes their orders |
| Gift → Category (many:1) | Restrict delete — cannot delete a category that has gifts |
| Gift → Donor (many:1) | Restrict delete — cannot delete a donor that has gifts |
| ProductCart → Gift (many:1) | Restrict delete |
| ProductPurchased → Gift (many:1) | Restrict delete |
| Gift.WinnerId → User | Nullable FK — set after lottery draw |

---

## GiftRepository — `IGiftRepository`

**File:** `Repositories/GiftRepository.cs`

| Method | Signature | Description |
|---|---|---|
| GetAllGiftsAsync | `Task<List<Gift>>` | Fetch all gifts, include Category and Donor navigation properties |
| GetGiftByIdAsync | `Task<Gift?>` | Find by primary key |
| CreateGiftAsync | `Task<Gift>` (gift entity) | Add and save gift to DB |
| UpdateGiftAsync | `Task<Gift?>` (id, updated entity) | Find, update fields, save |
| DeleteGiftAsync | `Task<bool>` (id) | Find and remove; return false if not found |
| GetGiftsByDonorNameAsync | `Task<List<Gift>>` (donorName) | Filter gifts where `Donor.Name` matches |
| GetGiftsByCategoryIdAsync | `Task<List<Gift>>` (categoryId) | Filter gifts by `CategoryId` |
| SearchGiftsByNameAsync | `Task<List<Gift>>` (name) | Case-insensitive `Contains` search on `Gift.Name` |
| GetDonorByGiftIdAsync | `Task<Donor?>` (giftId) | Load gift then return its Donor |
| GetGiftsByPurchaseCountAsync | `Task<List<Gift>>` (count) | Return gifts with exactly `count` purchases |
| LotteryForGiftAsync | `Task<User?>` (giftId) | Select a random user from `ProductPurchased` for this gift; set `Gift.WinnerId`; save |

**Important — LotteryForGiftAsync implementation notes:**
- Load the gift with `Purchaseds` collection (include → `ThenInclude(p => p.User)`).
- Build a **weighted ticket pool**: for each `ProductPurchased` record, add the user `p.Count` times (`Enumerable.Repeat(p.User, p.Count)`). This means buying more tickets = higher chance of winning.
- Randomly pick one entry from the flat pool using `new Random().Next(pool.Count)`.
- Set `gift.WinnerId = winner.Id` and call `SaveChangesAsync`.
- Return the selected `User` (or `null` if gift not found or has no purchases).

**GiftRepository - DeleteGiftAsync extra rule:**
- Returns `false` (without deleting) if the gift has any `ProductPurchased` records — a gift that has been purchased cannot be deleted.
- Also removes related `ProductCart` items before deleting the gift.

**GiftRepository - SearchGiftsByNameAsync:**
- Uses `EF.Functions.Like(g.Name, $"%{name}%")` — this is a SQL `LIKE` query, not a C# `Contains`.

---

## UserRepository — `IUserRepository`

**File:** `Repositories/UserRepository.cs`

| Method | Signature | Description |
|---|---|---|
| GetAllAsync | `Task<IEnumerable<User>>` | Get all users |
| GetByIdAsync | `Task<User?>` (id) | Find user by primary key |
| GetByEmailAsync | `Task<User?>` (email) | Find user by email (for login) |
| CreateAsync | `Task<User>` (user entity) | Add and save new user |
| UpdateAsync | `Task<User?>` (user entity with Id) | Find by Id, copy all values via `SetValues`, save |
| DeleteAsync | `Task<bool>` (id) | Remove user and save; return false if not found |
| ExistsAsync | `Task<bool>` (id) | Check if user with id exists |
| EmailExistsAsync | `Task<bool>` (email) | Check if email is already registered |
| GetByResetTokenAsync | `Task<User?>` (token) | Find user by `ResetPasswordToken` field (for password reset) |

**Notes:**
- Password hashing (BCrypt) is done in the service layer, not in the repository.
- `ResetPasswordToken` and its expiry are fields on the `User` entity added in migration `AddPasswordReset`.
- Password reset flow: service calls `GetByResetTokenAsync`, validates expiry, updates `PasswordHash` and clears the token fields, then calls `UpdateAsync`.

---

## CartRepository — `ICartRepository`

**File:** `Repositories/CartRepository.cs`

| Method | Signature | Description |
|---|---|---|
| GetCartByUserIdAsync | `Task<List<ProductCart>>` (userId) | Get all cart items for a user; include `Gift` navigation |
| AddToCartAsync | `Task<ProductCart>` (cartItem entity) | Add cart item and save |
| RemoveFromCartAsync | `Task<bool>` (cartItemId) | Find by id and remove; return false if not found |

---

## OrderRepository — `IOrderRepository`

**File:** `Repositories/OrderRepository.cs`

| Method | Signature | Description |
|---|---|---|
| GetAllOrdersAsync | `Task<List<Order>>` | Get all orders; include `User` and `ListOrder` (ProductPurchased with Gift) navigation |
| GetOrdersByUserIdAsync | `Task<List<Order>>` (userId) | Get orders for a specific user |
| CreateOrderAsync | `Task<Order>` (order entity) | Add order and save |

---

## CategoryRepository — `ICategoryRepository`

**File:** `Repositories/CategoryRepository.cs`

| Method | Signature | Description |
|---|---|---|
| GetAllCategoriesAsync | `Task<List<Category>>` | Get all categories |
| GetCategoryByIdAsync | `Task<Category?>` (id) | Find by primary key |
| CreateCategoryAsync | `Task<Category>` (entity) | Add and save |
| UpdateCategoryAsync | `Task<Category?>` (id, entity) | Find, update name, save |
| DeleteCategoryAsync | `Task<bool>` (id) | Remove category; fails if gifts are assigned (FK restrict) |

---

## DonorRepository — `IDonorRepository`

**File:** `Repositories/DonorRepository.cs`

| Method | Signature | Description |
|---|---|---|
| GetAllDonorsAsync | `Task<List<Donor>>` | Get all donors |
| GetDonorByIdAsync | `Task<Donor?>` (id) | Find by primary key |
| CreateDonorAsync | `Task<Donor>` (entity) | Add and save |
| UpdateDonorAsync | `Task<Donor?>` (id, entity) | Find, update fields, save |
| DeleteDonorAsync | `Task<bool>` (id) | Remove donor; fails if gifts are assigned (FK restrict) |

---

## EmailRepository — `IEmailRepository`

**File:** `Repositories/EmailRepository.cs`

| Method | Signature | Description |
|---|---|---|
| GetWinnerDetailsAsync | `Task<WinnerDetailsDto?>` (giftId) | Load gift with winner user and donor — used by EmailService to build the winner notification email |

**Notes:**
- This repository reads data needed for email composition; the actual SMTP sending is in `EmailService`.
- Returns a `WinnerDetailsDto` that combines fields from `Gift`, `User` (winner), and `Donor`.

---

## EF Core Query Guidelines

- Use `.Include()` for navigation properties needed in the same request — avoid N+1 queries.
- Use `.AsNoTracking()` on read-only queries for performance.
- Use `.FirstOrDefaultAsync()` for single lookups.
- Use `.ToListAsync()` for collection queries.
- Never call `SaveChangesAsync` more than once per operation.
- Never expose `IQueryable` outside the repository — return materialized results (`List<T>`, `T?`).

---

## Adding a New Repository

1. Create interface `IXxxRepository.cs` in `Repositories/`.
2. Create implementation `XxxRepository.cs` in `Repositories/`.
3. Inject `StoreContextDB` via constructor.
4. Register in `Program.cs`:
   ```csharp
   builder.Services.AddScoped<IXxxRepository, XxxRepository>();
   ```
5. Inject the interface into the corresponding service (never inject a concrete repository class).
