# Modernisasi Mango_MicroServices

Catatan perubahan teknis untuk repository **Mango_MicroServices** (branch `modernisasi`).

## Ringkasan Versi (Sebelum vs Sesudah)

| Komponen | Sebelum | Sesudah |
| --- | --- | --- |
| Target Framework | `.NET 8.0` | `.NET 10.0` (LTS) |
| Solution Format | `.sln` / `.slnx` (.NET 8) | `Mango.slnx` (.NET 10, ditambah `Mango.IntegrationTests`) |
| ASP.NET Core / EF Core / Identity / JwtBearer | `8.x` | `10.0.16` |
| Ocelot API Gateway | `23.4.3` | `25.0.3` |
| Swashbuckle.AspNetCore | `6.6.2` | `11.0.1` (OpenAPI 3.x) |
| Stripe.net | `41.13.0` / `47.x` | `53.2.1` |
| System.IdentityModel.Tokens.Jwt | Transitif / `7.x` | `8.25.0` (eksplisit di `Mango.Web`) |
| Microsoft.AspNetCore.Mvc.NewtonsoftJson | `8.x` | `10.0.16` (termasuk override transitif Ocelot) |
| Microsoft.Bcl.Cryptography | Transitif rentan (`10.0.2`) | `10.0.16` (mengatasi NU1903) |
| AutoMapper + DI Extension | `12.0.1` | **Dihapus** — diganti mapper statis tipe aman di `MappingConfig.cs` |
| IdentityModel | `6.1.0` (tidak terpakai) | **Dihapus** |
| Automated Tests | Tidak ada | **Ditambahkan** `Mango.IntegrationTests` (xUnit 2.9.3 + `WebApplicationFactory` 10.0.16 + SQLite 10.0.16) |

## Perubahan Utama dan Alasannya

### 1. Pembersihan Secret & Struktur Solution
- Menghapus file yatim `Program.cs` dan `appsettings.json` di root solusi yang bukan bagian dari project manapun.
- Menghapus `Console.WriteLine` yang mencetak `Stripe:SecretKey` saat startup di `Mango.Service.OrderApi/Program.cs`.
- Mengosongkan nilai `ApiSetting:Secret`, `ApiSetting:JwtOptions:Secret`, dan `Stripe:SecretKey` dari seluruh `appsettings.json`, menambahkan `<UserSecretsId>` pada Gateway dan kelima service API, mengganti connection string ke SQL Server LocalDB (`(localdb)\MSSQLLocalDB` per database), serta menyediakan `.env.example`.

### 2. Upgrade Bertahap .NET 8 -> .NET 9 -> .NET 10 LTS & Penggantian Paket Bermasalah
- Mengganti `AutoMapper` (yang lisensi komersialnya berubah pada versi baru) menjadi method ekspresi statis eksplisit (`ToDto()`, `ToEntity()`, `ToOrderHeaderDto()`, `ToOrderDetailsDto()`) per service sehingga nol dependensi refleksi saat runtime.
- Upgrade dua tahap melalui `.NET 9.0` (memverifikasi `dotnet build` bebas error di tiap tahap) lalu ke `.NET 10.0` LTS (`10.0.16`), menyesuaikan konfigurasi Swagger (`OpenApiSecurityScheme` dan `OpenApiSecuritySchemeReference` pada `Microsoft.OpenApi` 3.x), dan memverifikasi `dotnet list package --vulnerable --include-transitive` menghasilkan nol kerentanan pada ketujuh project.

### 3. Perbaikan Bug Integrasi, Keamanan, dan Ketahanan
- **Gateway (`ocelot.json`):** Memperbaiki route `/api/order/GetOrders/{userId}` yang sebelumnya memakai query template rusak (`?GetOrders=={userId}`) agar memetakan ke `/api/orderApi/GetOrders?userId={userId}`, menambah route `/api/order/GetOrders` untuk admin tanpa filter `userId`, serta menambah `AuthenticationOptions` (`Bearer`) pada route tulis Coupon (`POST`/`PUT`/`DELETE`).
- **OrderService (`Mango.Web`):** Memperbaiki URL `GetAllOrderAsync` saat `userId` kosong agar tidak menghasilkan trailing slash bermasalah, dan menghapus body dari `GET` di `ProductService.GetProductByIdAsync`.
- **ShoppingCartApi (`CartsController`):** Memperbaiki binding `RemoveCartDetails` dari `[FromBody] int cartdDetailsId` ke `[FromRoute] int cartDetailsId` sesuai template route dan panggilan `Mango.Web`; menambah null guard saat produk tidak ditemukan di `GetCart`, validasi `CartDetails` di `CartUpsert`, null guard kupon di `ApplyCoupon`, serta mengisi `_response.IsSuccess = false` di blok `catch`.
- **Inter-service Auth Handler:** `BackEndApiAuthenticationHttpClientHandler` pada `ShoppingCartApi` dan `OrderApi` sekarang fallback ke header `Authorization` masuk apabila token belum tersimpan di `AuthenticationProperties`, tidak menambahkan header `Bearer` kosong, serta memeriksa `HttpContext` null.
- **OrderApi (`OrderController`):** Memperbaiki IDOR pada endpoint `Gets` dan `Get` agar user non-ADMIN hanya dapat membaca order milik claim `sub`/`NameIdentifier`-nya sendiri; memperbaiki seluruh blok `catch` agar mengeset `_response.IsSuccess = false`; menambahkan guard jika `Stripe:SecretKey` kosong agar operasional non-Stripe (mis. `CouponController.Post`/`Delete` dan `OrderController.UpdateOrderStatus` pembatalan lokal) tetap berfungsi, dan `CreateStripeSession`/`ValidateStripeSession` mengembalikan pesan error terkontrol tanpa crash.
- **ProductApi (`ProductController`):** Menambahkan `Directory.CreateDirectory` sebelum menulis gambar ke `wwwroot/ProductImages` dan menggunakan `FirstOrDefault` yang aman.
- **AuthApi:** Mengubah `AssignRole` dari `.GetAwaiter().GetResult()` menjadi `async`/`await` penuh dengan pencarian email case-insensitive, serta memvalidasi `Secret` JWT di startup Gateway & API agar gagal lebih cepat dengan pesan jelas jika belum dikonfigurasi.
- **MVC Web (`BaseService`, `CartController`, `AuthController`):** Memperbaiki `MultipartFormData` agar menggunakan `IFormFile` dan mengeset `message.Content` untuk DTO non-file; mencegah pengiriman header `Bearer ` kosong; menambah guard `response.IsSuccess` sebelum deserialisasi payload Order/Stripe.

### 4. Fitur Tambahan (Kontribusi Sendiri)
- **Unified `/health` Endpoints:** Setiap API DB memiliki `DatabaseHealthCheck` (`CanConnectAsync`) di `/health`, dan `Mango.GateAwaySolution` serta `Mango.Web` mengekspos `/health` JSON sebelum middleware Ocelot (`UseHealthChecks`).
- **Correlation ID Propagation (`X-Correlation-Id`):** `CorrelationIdMiddleware` pada ketujuh project membaca atau membuat `X-Correlation-Id`, mencatatnya di logging scope, menyertakannya pada response header, dan meneruskannya ke downstream melalui `CorrelationIdDelegatingHandler` (`Mango.Web`), pipeline Ocelot, serta `BackEndApiAuthenticationHttpClientHandler` (`ShoppingCartApi`, `OrderApi`).
- **Automated Cross-Service Integration Tests (`Mango.IntegrationTests`):** Suite xUnit + `WebApplicationFactory` (SQLite in-memory per service + `IMessageInvokerPool` in-memory untuk Ocelot) yang menguji endpoint `/health`, auth JWT + RBAC (`401`/`403`), alur Product -> Coupon -> Cart (agregasi antar-service + diskon + remove item) -> Order -> IDOR check -> local cancel -> Stripe empty-key guard -> propagasi `X-Correlation-Id` di seluruh hop.

## Yang Perlu Dites Manual oleh Developer

1. **Menjalankan Seluruh 7 Project Sekaligus ke `(localdb)\MSSQLLocalDB`:** Set secret JWT yang sama (`>= 32` karakter) ke seluruh service + Gateway via `dotnet user-secrets` atau `.env`, lalu jalankan ketujuh service bersamaan (Visual Studio Multiple Startup Projects) untuk memverifikasi rendering view Razor `Mango.Web` secara visual di browser (`https://localhost:7005`).
2. **Checkout & Refund Stripe Mode Test (Opsional):** Jika ingin menguji alur redirect Stripe Checkout dan refund sesungguhnya, isi `Stripe:SecretKey` dengan key test pribadi (`sk_test_...`) di user secrets `Mango.Service.CouponAPI` dan `Mango.Service.OrderApi`. (Saat test otomatis, Stripe dijalankan pada mode lokal tanpa key eksternal.)
3. **Upload Gambar Produk via UI Web:** Buat atau edit produk dengan file gambar di UI `Mango.Web` dan pastikan file tersimpan di `Mango.Service.ProductApi/wwwroot/ProductImages` serta tampil di catalog.
