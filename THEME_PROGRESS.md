# Progres Migrasi Theme (Bootswatch v6 Morph)

Branch: `feature/new-theme`

## Selesai
- Fondasi CSS Morph v6 (`Mango.Web/wwwroot/css/morph-theme.css`, `Mango.Web/wwwroot/css/site.css`).
- `_Layout.cshtml`, `_Layout.cshtml.css`, `Error.cshtml`, dan `wwwroot/js/site.js` (deteksi `prefers-color-scheme` tanpa kedipan, navbar & mobile drawer, dropdown `.menu`).

## Sedang Dikerjakan
- Halaman `Home` (`Index.cshtml`, `ProductDetail.cshtml`, `Privacy.cshtml`).

## Berikutnya
1. `Auth` (`Login.cshtml`, `Register.cshtml`)
2. `Product` (`ProductIndex.cshtml`, `ProductCreate.cshtml`, `ProductEdit.cshtml`, `ProductDelete.cshtml`)
3. `Coupon` (`CouponIndex.cshtml`, `CouponCreate.cshtml`, `CouponDelete.cshtml`)
4. `Cart` (`CartIndex.cshtml`, `CartCheckOut.cshtml`, `Confirmation.cshtml`)
5. `Order` (`OrderIndex.cshtml`, `OrderDetails.cshtml`, `wwwroot/js/Order.js`)
6. Verifikasi akhir (`dotnet build`, dark/light, desktop/mobile) & `git push`
