# KhoHang – Website quản lý kho (ASP.NET Core MVC + SQL Server)

Bản MVP theo tài liệu "Kế hoạch thiết kế Website Quản lý Kho hàng": đăng nhập, phân quyền theo vai trò, danh mục, kho và vị trí, phiếu nhập và phiếu xuất có duyệt và ghi sổ, tồn kho theo lô/hạn dùng, thẻ kho, dashboard.

## 1. Cần cài trước (Visual Studio Code)

| Thành phần | Cách cài / kiểm tra |
| --- | --- |
| .NET 10 SDK | Tải tại dotnet.microsoft.com → .NET 10 → SDK (Windows x64). Kiểm tra: `dotnet --list-sdks` |
| Extension **C# Dev Kit** | VS Code sẽ gợi ý khi mở thư mục (đã khai báo trong `.vscode/extensions.json`) |
| Extension **SQL Server (mssql)** | Không bắt buộc; dùng để xem bảng, chạy truy vấn ngay trong VS Code |
| SQL Server | VS Code không kèm SQL Server. Cài **SQL Server 2025 Express** (miễn phí). Khi cài, chọn *Download Media* → **LocalDB** nếu muốn dùng chuỗi kết nối mặc định, hoặc cài bản Express đầy đủ rồi đổi chuỗi kết nối như mục 3 |

Nếu máy chỉ có .NET 8 hoặc 9: mở `src/KhoHang.Web/KhoHang.Web.csproj`, đổi `net10.0` thành `net8.0` (hoặc `net9.0`), đổi hai dòng `Version="10.0.*"` thành `8.0.*` (hoặc `9.0.*`), và sửa `net10.0` trong `.vscode/launch.json`.

Kiểm tra SQL Server đã chạy chưa (mở terminal):

```powershell
sqllocaldb info            # nếu dùng LocalDB, phải thấy MSSQLLocalDB
Get-Service *SQL*          # nếu dùng Express, phải thấy MSSQL$SQLEXPRESS đang Running
```

## 2. Chạy lần đầu trong VS Code

1. **File → Open Folder…** → chọn thư mục `KhoHang` (thư mục chứa `KhoHang.slnx`).
2. Nếu có thư mục `_vscode`: đổi tên nó thành `.vscode` (chuột phải → Rename trong khung Explorer). Thư mục này chứa cấu hình F5 và danh sách extension gợi ý.
3. Cài các extension VS Code gợi ý.
4. Mở terminal (**Ctrl + `**) và chạy một lần để tin chứng chỉ HTTPS dùng khi phát triển:

   ```powershell
   dotnet dev-certs https --trust
   ```

5. Nhấn **F5**, chọn cấu hình **KhoHang.Web (C# Dev Kit)**. Nếu cấu hình này báo lỗi, chọn **KhoHang.Web (coreclr)**.
6. Trình duyệt mở `https://localhost:7180`. Lần chạy đầu, ứng dụng tự tạo database `KhoHangDB` và dữ liệu mẫu (2 kho, 4 mặt hàng, 1 nhà cung cấp, 1 khách hàng).

Chạy bằng dòng lệnh, không cần debug:

```powershell
cd src/KhoHang.Web
dotnet run                 # chạy một lần
dotnet watch run           # tự tải lại khi sửa code
```

Dùng Visual Studio thay vì VS Code: mở `KhoHang.slnx` rồi nhấn F5.

## 3. Đổi chuỗi kết nối

Sửa `ConnectionStrings:Default` trong `src/KhoHang.Web/appsettings.json`:

```json
// SQL Server Express
"Default": "Server=.\\SQLEXPRESS;Database=KhoHangDB;Trusted_Connection=True;TrustServerCertificate=True"

// SQL Server có tài khoản riêng
"Default": "Server=TEN_MAY;Database=KhoHangDB;User Id=khohang_app;Password=...;TrustServerCertificate=True"
```

## 4. Tài khoản mẫu

| Tên đăng nhập | Mật khẩu | Vai trò |
| --- | --- | --- |
| admin | Admin@123 | Quản trị hệ thống |
| quanly | Quanly@123 | Quản lý kho (duyệt phiếu) |
| thukho | Thukho@123 | Thủ kho (lập phiếu, ghi sổ) |
| ketoan | Ketoan@123 | Kế toán kho (xem giá vốn, báo cáo) |

Đổi mật khẩu ngay sau khi chạy thật (menu tài khoản góc phải → Đổi mật khẩu).

## 5. Thử một vòng nghiệp vụ

1. Đăng nhập `thukho` → **Phiếu nhập** → Lập phiếu nhập, chọn nhà cung cấp, thêm dòng (có thể gõ mã `NUOC-500` vào ô quét mã rồi Enter), nhập số lô và hạn dùng → **Lưu và gửi duyệt**.
2. Đăng xuất, đăng nhập `quanly` → mở phiếu → **Duyệt**.
3. Đăng nhập lại `thukho` → mở phiếu → **Ghi sổ**. Tồn kho được cộng, giá vốn bình quân được tính lại.
4. **Phiếu xuất** → lập phiếu cho khách hàng → gửi duyệt. Khi `quanly` duyệt, hệ thống giữ chỗ hàng và tự chọn lô hết hạn trước (FEFO). Thủ kho ghi sổ để trừ tồn.
5. Xem **Tồn kho** và **Thẻ kho** để đối chiếu.
6. **Chuyển kho** → lập phiếu từ KHO01 sang KHO02 → gửi duyệt → `quanly` duyệt (giữ chỗ theo FEFO) → thủ kho bấm **Xuất hàng** (phiếu sang *Đang vận chuyển*) → bấm **Xác nhận nhận hàng**, nhập số thực nhận từng lô (nhận thiếu phải ghi chú). Chọn kho đến trùng kho đi để đổi ô kệ trong cùng kho.
7. **Kiểm kê** → `quanly` mở đợt (chọn kho, có thể giới hạn theo vị trí hoặc nhóm hàng): hệ thống chốt số sổ sách và tạm khóa ghi sổ nhập/xuất/chuyển trong phạm vi → thủ kho quét mã hoặc gõ số đếm, thêm dòng nếu thấy hàng ngoài sổ → gửi duyệt → `quanly` duyệt: tự sinh và ghi sổ **phiếu điều chỉnh**, mở khóa.

8. **Đơn vị quy đổi**: Hàng hóa → sửa `NUOC-500` → thêm đơn vị "Thùng" bằng 24 chai (có thể kèm mã vạch thùng). Trên phiếu, chọn đơn vị ở cột ĐVT hoặc quét mã vạch thùng; tồn kho luôn tính theo chai.
9. **Báo cáo** → *Nhập – xuất – tồn* chọn kỳ, kho, nhóm hàng → **Xuất Excel**. *Giá trị tồn* dành cho quản lý và kế toán.
10. **Khóa sổ tháng** (`ketoan` hoặc `admin`): khi mọi phiếu trong tháng đã ghi sổ, bấm khóa để chốt số dư. Chứng từ có ngày thuộc tháng đã khóa không ghi sổ được nữa; `admin` mở lại được tháng khóa gần nhất.

Người lập phiếu không được tự duyệt phiếu của mình (trừ tài khoản Admin, để tiện thử nghiệm).

## 6. Cấu trúc mã nguồn

```
src/KhoHang.Web/
├── Controllers/      Account, Home (dashboard, tìm nhanh), Products, Categories, Units, Warehouses,
│                     Suppliers/Customers (PartnersController), GoodsReceipts, GoodsIssues,
│                     StockTransfers, StockCounts + StockAdjustments, Inventory (tồn kho, thẻ kho),
│                     Reports (nhập – xuất – tồn, giá trị tồn, Excel, khóa sổ), Users
├── Data/             AppDbContext (cấu hình bảng, index, ràng buộc), DbSeeder (dữ liệu mẫu), Migrations/
├── Infrastructure/   Roles (vai trò, nhóm quyền), Helpers (định dạng số/ngày, phân trang, mật khẩu)
├── Models/           Entity: danh mục, kho, lô, tồn kho, sổ cái, phiếu nhập/xuất
├── Services/         StockService (duyệt, giữ chỗ, ghi sổ có khóa dòng, khóa khi kiểm kê),
│                     TransferService (chuyển kho 2 bước), StockCountService (kiểm kê, điều chỉnh),
│                     ReportService (báo cáo, khóa sổ tháng), WarehouseAccess (giới hạn theo kho được giao),
│                     DocumentNumberService, LookupService
├── ViewModels/       Model cho form và màn hình
├── Views/            Razor views (Bootstrap 5)
└── wwwroot/          site.css (giao diện), doc-lines.js (dòng phiếu, quét mã vạch, tồn khả dụng)
```

Nguyên tắc chính:

- Tồn kho chỉ thay đổi khi **ghi sổ**. Mỗi lần ghi sổ cập nhật bảng `Inventory` và sổ cái `InventoryTransactions` trong cùng một transaction.
- Khi ghi sổ hoặc giữ chỗ, các dòng tồn của mặt hàng bị khóa (`UPDLOCK, HOLDLOCK`) để hai người thao tác cùng lúc không làm tồn âm.
- Bảng `Inventory` có ràng buộc CHECK: tồn không âm và số giữ chỗ không vượt tồn thực.
- Giá vốn tính theo bình quân gia quyền, cập nhật mỗi lần ghi sổ phiếu nhập.
- Dòng phiếu lưu đơn vị và hệ số quy đổi tại lúc lập; mọi tính toán tồn dùng số lượng quy về đơn vị cơ bản.
- Báo cáo lấy tồn đầu kỳ từ số dư tháng đã khóa gần nhất (`PeriodBalances`) rồi cộng phát sinh, không quét toàn bộ sổ cái.

## 7. Phân quyền

| Chức năng | Admin | Quản lý kho | Thủ kho | Kế toán |
| --- | --- | --- | --- | --- |
| Xem danh mục, tồn kho, thẻ kho, phiếu | ✓ | ✓ | ✓ | ✓ |
| Sửa hàng hóa, nhóm, đơn vị, kho | ✓ | ✓ | | |
| Sửa nhà cung cấp, khách hàng | ✓ | ✓ | ✓ | |
| Lập, sửa, gửi duyệt, ghi sổ phiếu | ✓ | ✓ | ✓ | |
| Duyệt, từ chối, hủy phiếu | ✓ | ✓ | | |
| Xem giá vốn, giá trị tồn | ✓ | ✓ | | ✓ |
| Khóa sổ tháng | ✓ | | | ✓ |
| Mở lại sổ đã khóa | ✓ | | | |
| Quản lý người dùng | ✓ | | | |

**Giới hạn theo kho:** ở Người dùng, tick các *Kho được giao*. Người dùng đó chỉ thấy và thao tác phiếu, tồn kho, báo cáo của các kho này (phiếu chuyển kho: xem khi được giao kho đi hoặc kho đến, xuất hàng cần kho đi, nhận hàng cần kho đến). Không tick kho nào thì được thao tác mọi kho; Admin luôn có mọi kho.

## 8. Chưa có trong bản MVP (theo lộ trình)

- Phiếu điều chỉnh lập tay (hiện phiếu điều chỉnh chỉ sinh từ kiểm kê); quy trình xử lý chênh lệch khi chuyển kho nhận thiếu
- Đơn mua hàng
- Báo cáo tuổi tồn, hàng chậm luân chuyển, nhập theo nhà cung cấp, xuất theo khách hàng; xuất PDF
- Ô chọn kho đang làm việc trên thanh đầu trang; vai trò Mua hàng, Kinh doanh, Ban giám đốc; tick quyền chi tiết
- Thông báo realtime (SignalR), email cảnh báo (Hangfire), nhật ký thao tác (AuditLogs)
- Khóa tài khoản sau nhiều lần đăng nhập sai, quên mật khẩu qua email

## 9. Migrations (cấu trúc database)

Ứng dụng tự áp dụng các migration trong `src/KhoHang.Web/Data/Migrations` mỗi lần khởi động (`MigrateAsync`). Công cụ `dotnet-ef` được khai báo trong `dotnet-tools.json` ở thư mục gốc:

```powershell
dotnet tool restore
dotnet dotnet-ef migrations add TenThayDoi --project src/KhoHang.Web --output-dir Data/Migrations
```

Database tạo bằng bản cũ (dùng `EnsureCreated`, chưa có bảng `__EFMigrationsHistory`) sẽ báo lỗi khi khởi động. Nếu cấu trúc trùng với migration `InitialCreate`, đánh dấu migration đó là đã áp dụng rồi chạy lại:

```sql
CREATE TABLE [__EFMigrationsHistory] ([MigrationId] nvarchar(150) NOT NULL PRIMARY KEY, [ProductVersion] nvarchar(32) NOT NULL);
INSERT INTO [__EFMigrationsHistory] VALUES (N'20261117160044_InitialCreate', N'10.0.15');
```

Database chỉ có dữ liệu thử thì xóa đi cho ứng dụng tạo lại là đơn giản nhất.

## 10. Kiểm thử nghiệp vụ

`tests/flow_test.py` chạy một vòng nghiệp vụ đầy đủ qua HTTP trên **database riêng cho test** rồi đối soát sổ cái với bảng tồn (cần Python 3 và `sqlcmd`):

```powershell
$env:ConnectionStrings__Default = "Server=(localdb)\MSSQLLocalDB;Database=KhoHangDB_Test;Trusted_Connection=True;TrustServerCertificate=True"
dotnet run --project src/KhoHang.Web --launch-profile http
# cửa sổ khác:
python tests/flow_test.py
```

Test cần database test mới (xóa `KhoHangDB_Test` trước mỗi lần chạy lại). Script từ chối chạy trên `KhoHangDB`.
