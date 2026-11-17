using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using KhoHang.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

[Authorize(Roles = Roles.Admin)]
public class UsersController(AppDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        ViewBag.UserWarehouses = (await db.UserWarehouses.Select(x => new { x.UserId, x.Warehouse!.Code }).ToListAsync())
            .GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.Code).OrderBy(c => c)));
        return View(await db.Users.OrderBy(u => u.UserName).ToListAsync());
    }

    public async Task<IActionResult> Create()
    {
        await LoadWarehousesAsync();
        return View("Edit", new UserFormVm { Role = Roles.Storekeeper });
    }

    public async Task<IActionResult> Edit(int id)
    {
        var u = await db.Users.FindAsync(id);
        if (u == null) return NotFound();
        await LoadWarehousesAsync();
        return View(new UserFormVm
        {
            Id = u.Id,
            UserName = u.UserName,
            FullName = u.FullName,
            Email = u.Email,
            Role = u.Role,
            IsActive = u.IsActive,
            WarehouseIds = await db.UserWarehouses.Where(x => x.UserId == id).Select(x => x.WarehouseId).ToListAsync()
        });
    }

    [HttpPost]
    public async Task<IActionResult> Save(UserFormVm vm)
    {
        vm.UserName = (vm.UserName ?? "").Trim().ToLowerInvariant();

        if (!Roles.All.Contains(vm.Role))
            ModelState.AddModelError(nameof(vm.Role), "Vai trò không hợp lệ.");
        if (await db.Users.AnyAsync(u => u.UserName == vm.UserName && u.Id != vm.Id))
            ModelState.AddModelError(nameof(vm.UserName), "Tên đăng nhập đã tồn tại.");
        if (vm.Id == 0 && string.IsNullOrEmpty(vm.Password))
            ModelState.AddModelError(nameof(vm.Password), "Vui lòng đặt mật khẩu cho tài khoản mới.");
        if (vm.Id == User.GetUserId() && (!vm.IsActive || vm.Role != Roles.Admin))
            ModelState.AddModelError("", "Bạn không thể tự khóa hoặc tự bỏ quyền quản trị của chính mình.");

        if (!ModelState.IsValid)
        {
            await LoadWarehousesAsync();
            return View("Edit", vm);
        }

        AppUser u;
        if (vm.Id == 0)
        {
            u = new AppUser();
            db.Users.Add(u);
        }
        else
        {
            u = await db.Users.FindAsync(vm.Id) ?? throw new BusinessException("Không tìm thấy người dùng.");
        }

        u.UserName = vm.UserName;
        u.FullName = vm.FullName.Trim();
        u.Email = vm.Email?.Trim();
        u.Role = vm.Role;
        u.IsActive = vm.IsActive;
        if (!string.IsNullOrEmpty(vm.Password))
            u.PasswordHash = Passwords.Hash(u, vm.Password);

        await db.SaveChangesAsync();

        // Kho được giao (quản trị luôn thao tác mọi kho nên không lưu)
        await db.UserWarehouses.Where(x => x.UserId == u.Id).ExecuteDeleteAsync();
        if (u.Role != Roles.Admin)
        {
            var valid = await db.Warehouses.Where(w => vm.WarehouseIds.Contains(w.Id)).Select(w => w.Id).ToListAsync();
            db.UserWarehouses.AddRange(valid.Select(w => new UserWarehouse { UserId = u.Id, WarehouseId = w }));
            await db.SaveChangesAsync();
        }

        TempData["Success"] = $"Đã lưu tài khoản {u.UserName}.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadWarehousesAsync() =>
        ViewBag.AllWarehouses = await db.Warehouses.OrderBy(w => w.Code).Select(w => new { w.Id, w.Code, w.Name, w.IsActive })
            .ToListAsync()
            .ContinueWith(t => t.Result.Select(w => (w.Id, Text: $"{w.Code} - {w.Name}{(w.IsActive ? "" : " (ngừng dùng)")}")).ToList());
}
