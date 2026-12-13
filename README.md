# Mango Microservices

An ASP.NET Core microservices e-commerce storefront and order management platform built with an API Gateway (Ocelot), five domain APIs (Auth, Product, Coupon, Shopping Cart, Order), and an ASP.NET Core MVC web client. It demonstrates isolated service databases, JWT bearer authentication, inter-service HTTP communication, and end-to-end request correlation.

> **Project Origin:** Built initially following a .NET microservices e-commerce storefront course architecture ("Mango"), then independently modernized to `.NET 10 LTS` with static typed mappers, Gateway route and authorization bug fixes, `/health` endpoints, `X-Correlation-Id` tracing across hops, and an automated `WebApplicationFactory` integration test suite.

## Verified Features

- **JWT Authentication & Role Authorization (`AuthApi`):** User registration, login with JWT claims (`sub`, `name`, `email`, role), and role assignment (`ADMIN`, `CUSTOMER`) verified through automated HTTP tests.
- **API Gateway Routing & Auth Enforcement (`Ocelot`):** Centralized `/api/*` routing with JWT Bearer verification for protected Product, Coupon, Cart, and Order endpoints.
- **Product & Coupon Management (`ProductApi`, `CouponAPI`):** Admin-protected CRUD for catalog items and discount coupons, including safe optional Stripe coupon sync when a test key is configured and automatic image folder creation.
- **Cross-Service Cart Aggregation (`ShoppingCartApi`):** Cart upsert, coupon application (`ShoppingCartApi -> CouponAPI`), live product total calculation (`ShoppingCartApi -> ProductApi`) with Bearer token forwarding, and line-item removal.
- **Order Creation & Ownership Checks (`OrderApi`):** Order placement from cart payloads, user-scoped order listing/detail lookup (preventing non-admin IDOR), local order status transitions, and optional Stripe Checkout/Refund integration when `Stripe:SecretKey` is configured.
- **Self-Added Observability:**
  - `/health` JSON endpoints on Gateway and all domain services (verifying SQL database connectivity via `CanConnectAsync`).
  - `X-Correlation-Id` header generation and propagation across `Mango.Web` -> Gateway -> downstream APIs -> internal HTTP clients.
- **Browser UI & Live Stripe Checkout:** MVC Razor views (`Mango.Web`) and external Stripe Checkout redirects are wired cleanly with null guards, but require multi-process startup and a Stripe test key for visual/manual browser verification.

## Tech Stack

| Layer | Technology / Package | Version |
| --- | --- | --- |
| Runtime & SDK | `.NET SDK` / `.NET 10 LTS` | `10.0.16` |
| API Gateway | `Ocelot` | `25.0.3` |
| Data Access & Auth | `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.AspNetCore.Identity.EntityFrameworkCore` | `10.0.16` |
| JWT Security | `Microsoft.AspNetCore.Authentication.JwtBearer`, `System.IdentityModel.Tokens.Jwt` | `10.0.16` / `8.25.0` |
| API Documentation | `Swashbuckle.AspNetCore` (OpenAPI 3) | `11.0.1` |
| Payment Integration | `Stripe.net` (test mode optional) | `53.2.1` |
| Integration Testing | `xunit` (`2.9.3`), `Microsoft.AspNetCore.Mvc.Testing` (`10.0.16`), `Microsoft.EntityFrameworkCore.Sqlite` (`10.0.16`) | `.NET 10` |

## Screenshots

Manual screenshots can be added after starting all services locally:

- `[Placeholder: Product Catalog Home (Mango.Web)]`
- `[Placeholder: Admin Product & Coupon Management]`
- `[Placeholder: Shopping Cart with Applied Coupon Discount]`
- `[Placeholder: Order Management & Order Details]`
- `[Placeholder: Gateway & Service /health JSON Response]`

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`10.0.x`)
- SQL Server LocalDB (`(localdb)\MSSQLLocalDB`) or SQL Server instance matching your configured connection strings
- Optional: Stripe **test mode** secret key (`sk_test_...`) if testing live Stripe Checkout flows

## Installation & Configuration

1. Clone the repository and restore packages:

```bash
dotnet restore Mango.slnx
```

2. Configure the shared local JWT signing key (at least 32 characters; must be identical across `Mango.Service.AuthApi`, `Mango.GateAwaySolution`, and the four downstream APIs). See `.env.example` for environment variable names, or use `dotnet user-secrets` per project:

```powershell
$jwtSecret = "REPLACE_WITH_LOCAL_DEV_JWT_SECRET_AT_LEAST_32_CHARS"

dotnet user-secrets --project Mango.Service.AuthApi set "ApiSetting:JwtOptions:Secret" $jwtSecret
dotnet user-secrets --project Mango.GateAwaySolution set "ApiSetting:Secret" $jwtSecret
dotnet user-secrets --project Mango.Service.CouponAPI set "ApiSetting:Secret" $jwtSecret
dotnet user-secrets --project Mango.Service.ProductApi set "ApiSetting:Secret" $jwtSecret
dotnet user-secrets --project Mango.Service.ShoppingCartApi set "ApiSetting:Secret" $jwtSecret
dotnet user-secrets --project Mango.Service.OrderApi set "ApiSetting:Secret" $jwtSecret
```

3. *(Optional)* Configure Stripe test mode key for payment testing (leave unset for local mode without external Stripe calls):

```powershell
dotnet user-secrets --project Mango.Service.CouponAPI set "Stripe:SecretKey" "sk_test_REPLACE_WITH_YOUR_STRIPE_TEST_KEY"
dotnet user-secrets --project Mango.Service.OrderApi set "Stripe:SecretKey" "sk_test_REPLACE_WITH_YOUR_STRIPE_TEST_KEY"
```

## Database Setup & Running Locally

Each domain service uses its own LocalDB database (`Mango_Auth_Dev`, `Mango_Coupon_Dev`, `Mango_Product_Dev`, `Mango_Cart_Dev`, `Mango_Order_Dev` in `appsettings.json`) and applies pending EF Core migrations automatically on startup when not running in the `Testing` environment.

Default local HTTPS launch ports (`launchSettings.json`):

| Project | HTTPS URL | Role |
| --- | --- | --- |
| `Mango.Service.ProductApi` | `https://localhost:7000` | Product catalog & images |
| `Mango.Service.CouponAPI` | `https://localhost:7001` | Discount coupons |
| `Mango.Service.AuthApi` | `https://localhost:7002` | Registration, login, JWT tokens |
| `Mango.Service.ShoppingCartApi` | `https://localhost:7003` | Shopping cart & cross-service totals |
| `Mango.Service.OrderApi` | `https://localhost:7004` | Orders & optional Stripe payments |
| `Mango.GateAwaySolution` | `https://localhost:7777` | Ocelot API Gateway |
| `Mango.Web` | `https://localhost:7005` | ASP.NET Core MVC Storefront |

Start all 7 projects using Visual Studio **Multiple Startup Projects**, or run each project from separate terminals:

```bash
dotnet run --project Mango.Service.AuthApi --launch-profile https
dotnet run --project Mango.Service.ProductApi --launch-profile https
dotnet run --project Mango.Service.CouponAPI --launch-profile https
dotnet run --project Mango.Service.ShoppingCartApi --launch-profile https
dotnet run --project Mango.Service.OrderApi --launch-profile https
dotnet run --project Mango.GateAwaySolution --launch-profile https
dotnet run --project Mango.Web --launch-profile https
```

## Project Structure

```text
Mango_MicroServices/
├── Mango.GateAwaySolution/       # Ocelot gateway routing, JWT auth, /health, X-Correlation-Id
├── Mango.Service.AuthApi/        # ASP.NET Identity users, roles, JWT token generation
├── Mango.Service.ProductApi/     # Product CRUD + image upload handling
├── Mango.Service.CouponAPI/      # Coupon CRUD + optional Stripe coupon sync
├── Mango.Service.ShoppingCartApi/# Cart persistence + ProductApi & CouponAPI aggregation
├── Mango.Service.OrderApi/       # Order persistence, ownership checks, Stripe integration
├── Mango.Web/                    # ASP.NET Core MVC storefront client
├── Mango.IntegrationTests/       # End-to-end xUnit + WebApplicationFactory test suite
├── Mango.slnx                    # Solution definition
└── .env.example                  # Sample local environment variables
```

## Running Tests

Run the automated cross-service integration suite (spins up Gateway and all services in-memory using SQLite databases with no SQL Server or Stripe key required):

```bash
dotnet test Mango.slnx -m:1
```

## Product Seeding (DummyJSON)

`Mango.Service.ProductApi` includes an idempotent, one-time CLI seeder that fetches product titles, categories, and images from DummyJSON (`https://dummyjson.com/products?limit=0&select=title,category,thumbnail,images`), maps categories to `CategoryName`, downloads images locally to `Mango.Service.ProductApi/wwwroot/ProductImages/`, and inserts products into `Mango_Product` without creating duplicates on repeated runs.

```bash
dotnet run --project Mango.Service.ProductApi -- --seed-products
```

- **Image Base URL:** Defaults to `https://localhost:7000` (override via `SeedSettings:ProductApiBaseUrl` if running `ProductApi` on a different URL).
- **Idempotency:** Products with an existing `ProductName` are skipped; already-downloaded image files are reused.
- **Gitignore:** Downloaded `dummy-*` images in `Mango.Service.ProductApi/wwwroot/ProductImages/` are ignored by `.gitignore`.
