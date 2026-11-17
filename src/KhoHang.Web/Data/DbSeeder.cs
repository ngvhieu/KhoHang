using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        // Bản MVP: tự tạo database nếu chưa có. Khi cấu trúc ổn định, chuyển sang EF Core Migrations (xem README).
        await db.Database.EnsureCreatedAsync();

        if (!await db.Users.AnyAsync())
        {
            db.Users.AddRange(
                NewUser("admin", "Quản trị hệ thống", Roles.Admin, "Admin@123"),
                NewUser("quanly", "Nguyễn Văn Quản", Roles.Manager, "Quanly@123"),
                NewUser("thukho", "Trần Thị Kho", Roles.Storekeeper, "Thukho@123"),
                NewUser("ketoan", "Lê Văn Toán", Roles.Accountant, "Ketoan@123"));
            await db.SaveChangesAsync();
        }

        if (!await db.Units.AnyAsync())
        {
            db.Units.AddRange(
                new Unit { Code = "CAI", Name = "Cái" },
                new Unit { Code = "HOP", Name = "Hộp" },
                new Unit { Code = "THUNG", Name = "Thùng" },
                new Unit { Code = "KG", Name = "Kg" },
                new Unit { Code = "CHAI", Name = "Chai" });
            await db.SaveChangesAsync();
        }

        if (!await db.Warehouses.AnyAsync())
        {
            var main = new Warehouse { Code = "KHO01", Name = "Kho tổng", Address = "Hà Nội" };
            main.Locations.AddRange(new[]
            {
                new Location { Code = "A-01-01", Name = "Khu A, kệ 1, ô 1" },
                new Location { Code = "A-01-02", Name = "Khu A, kệ 1, ô 2" },
                new Location { Code = "B-01-01", Name = "Khu B, kệ 1, ô 1" },
                new Location { Code = "CHO-KIEM", Name = "Khu chờ kiểm hàng" }
            });
            var branch = new Warehouse { Code = "KHO02", Name = "Kho chi nhánh", Address = "TP. Hồ Chí Minh" };
            branch.Locations.Add(new Location { Code = "A-01-01", Name = "Khu A, kệ 1, ô 1" });
            db.Warehouses.AddRange(main, branch);
            await db.SaveChangesAsync();
        }

        if (!await db.Categories.AnyAsync())
        {
            db.Categories.AddRange(
                new Category { Name = "Đồ uống" },
                new Category { Name = "Thực phẩm khô" },
                new Category { Name = "Văn phòng phẩm" });
            await db.SaveChangesAsync();
        }

        if (!await db.Products.AnyAsync())
        {
            var units = await db.Units.ToDictionaryAsync(u => u.Code, u => u.Id);
            var cats = await db.Categories.ToDictionaryAsync(c => c.Name, c => c.Id);
            db.Products.AddRange(
                new Product { Sku = "NUOC-500", Barcode = "8930000000011", Name = "Nước suối 500ml", UnitId = units["CHAI"], CategoryId = cats["Đồ uống"], MinStock = 100, TrackLot = true, TrackExpiry = true },
                new Product { Sku = "MI-GOI", Barcode = "8930000000028", Name = "Mì gói tôm chua cay", UnitId = units["THUNG"], CategoryId = cats["Thực phẩm khô"], MinStock = 20, TrackLot = true, TrackExpiry = true },
                new Product { Sku = "GIAY-A4", Barcode = "8930000000035", Name = "Giấy A4 70gsm", UnitId = units["HOP"], CategoryId = cats["Văn phòng phẩm"], MinStock = 10 },
                new Product { Sku = "BUT-BI", Name = "Bút bi xanh", UnitId = units["CAI"], CategoryId = cats["Văn phòng phẩm"], MinStock = 50 });
            await db.SaveChangesAsync();
        }

        if (!await db.Suppliers.AnyAsync())
        {
            db.Suppliers.Add(new Supplier { Code = "NCC001", Name = "Công ty TNHH Phân phối Minh An", Phone = "0241234567", TaxCode = "0101234567" });
            db.Customers.Add(new Customer { Code = "KH001", Name = "Cửa hàng Bình Minh", Phone = "0912345678" });
            await db.SaveChangesAsync();
        }
    }

    private static AppUser NewUser(string userName, string fullName, string role, string password)
    {
        var u = new AppUser { UserName = userName, FullName = fullName, Role = role };
        u.PasswordHash = Passwords.Hash(u, password);
        return u;
    }
}
