# Mango Microservices

An ASP.NET Core (`.NET 10`) microservices e-commerce storefront and order management platform built with an **Ocelot API Gateway**, **five domain microservices** (Auth, Product, Coupon, Shopping Cart, Order), and an **ASP.NET Core MVC** storefront (`Mango.Web`).

Deployed live on **Azure Container Apps** (scale-to-zero) backed by **Neon PostgreSQL**, **Cloudinary** media storage, and **Stripe Sandbox** checkout.

## Live Demo

- **Storefront (`mango-web`):** https://mango-web.orangesky-18066fb5.eastasia.azurecontainerapps.io
- **Unified API Documentation (Gateway Swagger UI):** https://mango-gateway.orangesky-18066fb5.eastasia.azurecontainerapps.io/swagger
- **Unified OpenAPI JSON:** https://mango-gateway.orangesky-18066fb5.eastasia.azurecontainerapps.io/swagger/v1/swagger.json

> **Note on Cold Start:** Services run with `min-replicas = 0` on Azure Container Apps and Neon PostgreSQL auto-suspend. The first request after an idle period may take a few seconds to wake the containers and database; subsequent warm requests are served in milliseconds.

---

## Architecture & Highlights

Only **2 services** (`mango-web` and `mango-gateway`) are exposed externally. All **5 backend APIs** run on internal-only ingress inside Azure Container Apps and are reachable exclusively through the Gateway or internal service mesh.

### Independent Engineering Enhancements (Beyond the Course)
- **`.NET 10` & PostgreSQL Migration:** Migrated all 5 domain APIs from SQL Server/LocalDB to `Npgsql.EntityFrameworkCore.PostgreSQL` (`10.0.*`) using isolated schemas (`auth`, `product`, `coupon`, `cart`, `orders`) plus `dataprotection` for persistent ASP.NET Core Data Protection keys across container restarts.
- **Unified Gateway Swagger UI:** Aggregated OpenAPI 3.0 documentation for all 5 internal backend services into a single Swagger UI at `/swagger` with Gateway-routed "Try it out" (`servers: [{ url: "/" }]`), Bearer JWT persistence, and 5-minute in-memory spec caching.
- **Security Hardening:**
  - Public `/api/auth/register` always assigns `CUSTOMER`; internal `/api/auth/external-login` and `/api/auth/assignRole` are never exposed through the Gateway and require `X-Internal-Api-Key` / `ADMIN` JWT.
  - Built-in `.NET 10` fixed-window IP rate limiting (`10 req / 60s` → `429 Too Many Requests` + `Retry-After`) on `/api/auth/login` and `/api/auth/register`.
  - Server-side price & coupon verification in `OrderApi` (client-sent prices/totals/discounts are ignored) and strict user-ownership checks to prevent IDOR.
  - Environment-driven initial Admin bootstrapping (`AdminBootstrap:Email` / `AdminBootstrap:Password`) with zero hardcoded secrets.
- **Cloud-Native Media & Payments:** Replaced local disk image storage with **Cloudinary** (`CloudinaryDotNet`) uploaded before DB insertion (preventing orphan rows), plus **Stripe Sandbox** checkout with product thumbnails, selective cart checkout, and unpaid order payment retry.
- **Scale-to-Zero & Performance Optimizations:**
  - Opt-in startup migrations (`Database:AutoMigrateOnStartup`, default `false` in Production) cutting cold-start time by ~70% and eliminating 15 startup SQL queries.
  - DB-free `/health` liveness probes (separated from `/health/ready`) so Neon PostgreSQL can auto-suspend when idle.
  - Short-lived `IMemoryCache` for product catalogs (auto-invalidated on writes), parallel `Cart` + `Product` fetches during checkout, `AsNoTracking()` async reads, `AddDbContextPool`, and PostgreSQL performance indexes.
  - Idempotent-only `ColdStartRetryDelegatingHandler` (retries `GET`/`HEAD`/`OPTIONS` on transient `502`/`503`/`504`, never retries non-idempotent writes).
- **UI & CI/CD:** Redesigned responsive storefront UI with mobile floating navigation, 7 multi-stage Linux Dockerfiles, automated GitHub Actions builds to GHCR, and a 23-test `WebApplicationFactory` cross-service integration test suite.

---

## Tech Stack

| Layer | Technology / Package |
| --- | --- |
| Runtime & SDK | `.NET 10` (`net10.0`) |
| API Gateway | `Ocelot` (`25.0.3`) + custom `GatewaySwaggerAggregator` + `Swashbuckle.AspNetCore.SwaggerUI` (`11.0.1`) |
| Database | PostgreSQL (Neon) via `Npgsql.EntityFrameworkCore.PostgreSQL` (`10.0.*`) |
| Auth & Identity | ASP.NET Core Identity, JWT Bearer (`System.IdentityModel.Tokens.Jwt`), optional Facebook OAuth |
| Media Storage | `CloudinaryDotNet` (Cloudinary CDN) |
| Payments | `Stripe.net` (Sandbox / `sk_test_` only) |
| Hosting & CI/CD | Azure Container Apps (`eastasia`), GitHub Actions → GHCR (`ghcr.io`) |
| Integration Testing | `xUnit`, `Microsoft.AspNetCore.Mvc.Testing`, EF Core InMemory/SQLite (23 tests) |

---

## Project Structure

```text
Mango_MicroServices/
├── Mango.GateAwaySolution/        # Ocelot API Gateway, unified Swagger UI, IP rate limiting, correlation IDs
├── Mango.Service.AuthApi/         # ASP.NET Identity, JWT issuance, Admin bootstrapper, rate limiting
├── Mango.Service.ProductApi/      # Product CRUD, Cloudinary image upload, cached catalog, DummyJSON seeder
├── Mango.Service.CouponAPI/       # Coupon CRUD & optional Stripe coupon sync
├── Mango.Service.ShoppingCartApi/ # Cart persistence, coupon validation, product aggregation
├── Mango.Service.OrderApi/        # Server-side pricing, ownership checks, Stripe Checkout & refund
├── Mango.Web/                     # ASP.NET Core MVC storefront, PostgreSQL Data Protection keys
├── Mango.IntegrationTests/        # 23 cross-service xUnit + WebApplicationFactory tests
├── .github/workflows/             # CI workflow building & pushing all 7 Linux container images to GHCR
└── Mango.slnx                     # Solution definition
```

---

## Running Locally

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- PostgreSQL database (e.g. [Neon](https://neon.tech) or local PostgreSQL)
- Cloudinary account (for product image uploads)
- Optional: Stripe **test mode** secret key (`sk_test_...`) and Facebook OAuth credentials

### Configuration
All secrets are provided via environment variables or `.NET user-secrets` (never committed to source control). See `.env.example` for the required variable names:
- `ConnectionStrings:DefaultConnection` (Npgsql PostgreSQL connection string)
- `ApiSetting:Secret` / `ApiSetting:JwtOptions:Secret` (shared JWT key, at least 32 characters)
- `InternalApi:Key` (shared key for internal Auth endpoints)
- `Cloudinary:CloudName`, `Cloudinary:ApiKey`, `Cloudinary:ApiSecret`
- `AdminBootstrap:Email`, `AdminBootstrap:Password`
- Optional: `Stripe:SecretKey` (`sk_test_...`), `Authentication:Facebook:AppId`, `Authentication:Facebook:AppSecret`

### Default Local Ports
| Project | HTTPS URL | Role |
| --- | --- | --- |
| `Mango.Service.ProductApi` | `https://localhost:7000` | Product catalog & Cloudinary images |
| `Mango.Service.CouponAPI` | `https://localhost:7001` | Discount coupons |
| `Mango.Service.AuthApi` | `https://localhost:7002` | Registration, login, JWT tokens |
| `Mango.Service.ShoppingCartApi` | `https://localhost:7003` | Shopping cart & totals |
| `Mango.Service.OrderApi` | `https://localhost:7004` | Orders & Stripe Sandbox checkout |
| `Mango.GateAwaySolution` | `https://localhost:7777` | Ocelot API Gateway & Unified Swagger UI (`/swagger`) |
| `Mango.Web` | `https://localhost:7005` | ASP.NET Core MVC Storefront |

### Running Tests
```bash
dotnet test Mango.IntegrationTests/Mango.IntegrationTests.csproj -m:1
```

### Product Seeding (DummyJSON → Cloudinary)
`Mango.Service.ProductApi` includes an idempotent CLI seeder that fetches products from DummyJSON, uploads their images directly to Cloudinary, and skips seeding automatically if the database already has more than 100 products:
```bash
dotnet run --project Mango.Service.ProductApi -- --seed-products
```

---

## Credits, License & Disclaimer

- **Course Attribution:** The initial project structure and domain concept ("Mango" microservices e-commerce application) originated as a learning project following Bhrugen Patel's Udemy course, **[.NET Core Microservices - The Complete Guide](https://www.udemy.com/course/net-core-microservices-the-complete-guide-net-6-mvc/)**.
- **Independent Work:** All subsequent modernization, `.NET 10` migration, PostgreSQL/Neon schema isolation, Cloudinary integration, Data Protection persistence, unified Ocelot Swagger UI, security hardening, rate limiting, UI redesign, Docker/GHCR CI/CD, Azure Container Apps deployment, integration test suite, and backend performance optimizations were independently engineered and maintained by **Defrian Aidi** ([@ajaRyan](https://github.com/ajaRyan)).
- **License & Usage Disclaimer:** Because this repository builds upon foundational material from a paid online course whose original companion repository does not include an open-source license, **this repository is intentionally unlicensed (All Rights Reserved)** and is published strictly for **educational and portfolio demonstration purposes**. Do not redistribute or use the course-derived portions commercially without permission from the respective copyright holders.
- **Demo Payment Notice:** Checkout runs exclusively in **Stripe Sandbox (test mode)**. Never enter real payment card details; use Stripe test cards such as `4242 4242 4242 4242`.
