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
    public async Task<IActionResult> Index() =>
        View(await db.Users.OrderBy(u => u.UserName).ToListAsync());

    public IActionResult Create() => View("Edit", new UserFormVm { Role = Roles.Storekeeper });

    public async Task<IActionResult> Edit(int id)
    {
        var u = await db.Users.FindAsync(id);
        if (u == null) return NotFound();
        return View(new UserFormVm
        {
            Id = u.Id,
            UserName = u.UserName,
            FullName = u.FullName,
            Email = u.Email,
            Role = u.Role,
            IsActive = u.IsActive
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
            return View("Edit", vm);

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
        TempData["Success"] = $"Đã lưu tài khoản {u.UserName}.";
        return RedirectToAction(nameof(Index));
    }
}
