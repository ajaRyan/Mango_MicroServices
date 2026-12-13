# Progres Migrasi Theme (Bootswatch v6 Morph)

Branch: `feature/new-theme`

## Selesai
- Fondasi CSS Morph v6 (`Mango.Web/wwwroot/css/morph-theme.css`) dan stylesheet ekstensi (`Mango.Web/wwwroot/css/site.css`) termasuk animasi float tombol (`prefers-reduced-motion` & `disabled` safe), validasi, DataTables, dan Toastr.

## Sedang Dikerjakan
- `_Layout.cshtml`, `_Layout.cshtml.css`, dan Shared views (`_Notifications.cshtml`, `Error.cshtml`).

## Berikutnya
1. `Home` (`Index.cshtml`, `ProductDetail.cshtml`, `Privacy.cshtml`)
2. `Auth` (`Login.cshtml`, `Register.cshtml`)
3. `Product` (`ProductIndex.cshtml`, `ProductCreate.cshtml`, `ProductEdit.cshtml`, `ProductDelete.cshtml`)
4. `Coupon` (`CouponIndex.cshtml`, `CouponCreate.cshtml`, `CouponDelete.cshtml`)
5. `Cart` (`CartIndex.cshtml`, `CartCheckOut.cshtml`, `Confirmation.cshtml`)
6. `Order` (`OrderIndex.cshtml`, `OrderDetails.cshtml`, `wwwroot/js/Order.js`)
7. Verifikasi akhir (`dotnet build`, dark/light, desktop/mobile) & `git push`
