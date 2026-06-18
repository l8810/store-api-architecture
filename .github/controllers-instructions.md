# Controllers — Detailed Reference

> Part of the AI instructions for this project. See [`instructions.md`](instructions.md) for architecture overview.

All controllers are in `server/StoreApi/StoreApi/Controllers/`.

Controllers follow these rules:
- Use `[ApiController]` and `[Route("api/[controller]")]` attributes.
- Accept and return DTOs only — never EF Core models.
- Call services (never repositories directly).
- Use `[Authorize]` for protected endpoints; admin-only endpoints additionally check role claim `"2"`.
- Return typed `ActionResult<T>` or `IActionResult`.

---

## AuthController — `/api/auth`

**File:** `AuthController.cs`  
**Auth required:** None (all endpoints are public)

| Method | Route | Body DTO | Returns | Description |
|---|---|---|---|---|
| POST | `/login` | `LoginRequestDTO` (email, password) | `LoginResponseDTO` (token, userId, role, name) | Authenticate user, issue JWT |
| POST | `/register` | `UserCreateDTO` (name, email, password) | `UserResponseDTO` | Create new user account (role defaults to 1) |
| POST | `/forgot-password` | `ForgotPasswordDTO` (email) | 200 OK (no body) | Generate reset token, send reset email |
| POST | `/reset-password` | `ResetPasswordDTO` (token, newPassword) | 200 OK | Validate token, hash new password, save |

**Notes:**
- Login failure returns `401 Unauthorized`.
- Register with duplicate email returns `409 Conflict` (not 400).
- Reset token is stored on the `User` entity with an expiry; expired tokens return `400`.

---

## GiftController — `/api/gift`

**File:** `GiftController.cs`  
**Auth required:** Varies per endpoint

| Method | Route | Auth | Body/Params | Returns | Description |
|---|---|---|---|---|---|
| GET | `/` | Public | — | `List<GiftDto>` | Get all gifts |
| GET | `/{id}` | Public | id (route) | `GiftDto` | Get gift by ID |
| POST | `/` | Manager (role=2) | `CreateGiftDto` | `GiftDto` (201) | Create new gift |
| PUT | `/{id}` | Manager (role=2) | id + `CreateGiftDto` | `GiftDto` | Update gift |
| DELETE | `/{id}` | Manager (role=2) | id (route) | 204 No Content | Delete gift |
| GET | `/donor` | Public | `?donorName=` (query) | `List<GiftDto>` | Filter by donor name |
| GET | `/category/{categoryId}` | Public | categoryId (route) | `List<GiftDto>` | Filter by category |
| GET | `/search` | Public | `?name=` (query) | `List<GiftDto>` | Search gifts by name |
| GET | `/{giftId}/donor` | Public | giftId (route) | `DonorDto` | Get donor info for a gift |
| GET | `/purchaseCount/{count}` | Public | count (route) | `List<GiftDto>` | Gifts filtered by purchase count |
| POST | `/{giftId}/lottery` | Manager (role=2) | giftId (route) | `UserWinerDTO` (Id, Name, Email) | Run lottery draw for a gift |

**Lottery endpoint notes:**
- Randomly selects from users who purchased this gift (`ProductPurchased`).
- Sets `Gift.WinnerId` in the database.
- Sends winner notification email via `IEmailService`.
- Returns `UserWinerDTO` (Id, Name, Email of the winner).
- Returns `400` if no purchasers exist.

---

## CartController — `/api/cart`

**File:** `CartController.cs`  
**Auth required:** Authenticated user (`[Authorize]`)

| Method | Route | Body/Params | Returns | Description |
|---|---|---|---|---|
| GET | `/` | — | `List<CartDto>` | Get current user's cart items |
| POST | `/` | `CartDto` (giftId, count) | `CartDto` (201) | Add item to cart |
| DELETE | `/{id}` | id (route) | 204 No Content | Remove item from cart |

**Notes:**
- UserId is extracted from the JWT claim (not passed in the body).
- Adding an item that already exists may update count depending on service implementation.

---

## OrderController — `/api/order`

**File:** `OrderController.cs`  
**Auth required:** Manager only (role=2)

| Method | Route | Body/Params | Returns | Description |
|---|---|---|---|---|
| GET | `/` | — | `List<OrderDto>` | Get all orders (admin view) |

**Notes:**
- Orders are created by the checkout/cart flow (not via a direct API endpoint for users in current implementation).
- Each `OrderDto` includes `listOrder` (list of `ProductPurchasedDto`).

---

## CategoryController — `/api/category`

**File:** `CategoryController.cs`  
**Auth required:** Public for reads; Manager for writes

| Method | Route | Auth | Body/Params | Returns | Description |
|---|---|---|---|---|---|
| GET | `/` | Public | — | `List<CategoryDto>` | Get all categories |
| POST | `/` | Manager (role=2) | `CreateCategoryDto` (name) | `CategoryDto` (201) | Create category |
| PUT | `/{id}` | Manager (role=2) | id + `CreateCategoryDto` | `CategoryDto` | Update category |
| DELETE | `/{id}` | Manager (role=2) | id (route) | 204 No Content | Delete category |

**Notes:**
- Cannot delete a category that has gifts assigned to it (foreign key restrict).

---

## DonorController — `/api/donor`

**File:** `DonorController.cs`  
**Auth required:** Public for reads; Manager for writes

| Method | Route | Auth | Body/Params | Returns | Description |
|---|---|---|---|---|---|
| GET | `/` | Public | — | `List<DonorDto>` | Get all donors |
| POST | `/` | Manager (role=2) | `CreateDonorDto` (name, email, phone, address) | `DonorDto` (201) | Create donor |
| PUT | `/{id}` | Manager (role=2) | id + `CreateDonorDto` | `DonorDto` | Update donor |
| DELETE | `/{id}` | Manager (role=2) | id (route) | 204 No Content | Delete donor |

**Notes:**
- Cannot delete a donor who has gifts assigned to them (foreign key restrict).

---

## UserController — `/api/user`

**File:** `UserController.cs`  
**Auth required:** Authenticated user

| Method | Route | Body/Params | Returns | Description |
|---|---|---|---|---|
| GET | `/{id}` | id (route) | `UserResponseDTO` | Get user profile by ID |
| PUT | `/{id}` | id + update DTO | `UserResponseDTO` | Update user profile |

**Notes:**
- Users should only access their own profile (enforced by comparing JWT userId claim with route id).

---

## FileUploadController — `/api/fileupload`

**File:** `FileUploadController.cs`  
**Auth required:** Manager (role=2)

| Method | Route | Body/Params | Returns | Description |
|---|---|---|---|---|
| POST | `/` | `IFormFile` (multipart/form-data) | `{ fileName: string }` | Upload gift image, save to `wwwroot/` |

**Notes:**
- Uploaded files are stored in `wwwroot/` and served as static files.
- The returned `fileName` is used as the `Picture` field when creating/updating a gift.
- File type validation should be enforced (images only).

---

## Common HTTP Response Patterns

| Scenario | Status Code |
|---|---|
| Success (GET) | 200 OK |
| Success (POST/created) | 201 Created |
| Success (DELETE) | 204 No Content |
| Validation error / bad input | 400 Bad Request |
| Unauthenticated | 401 Unauthorized |
| Insufficient role | 403 Forbidden |
| Resource not found | 404 Not Found |
| Duplicate / conflict | 409 Conflict |
| Server error | 500 Internal Server Error |
