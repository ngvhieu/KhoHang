using System.Security.Claims;
using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class AccountController(AppDbContext db) : Controller
{
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");
        return View(new LoginVm { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> Login(LoginVm vm)
    {
        if (!ModelState.IsValid)
            return View(vm);

        var user = await db.Users.FirstOrDefaultAsync(u => u.UserName == vm.UserName.Trim());
        if (user == null || !user.IsActive || !Passwords.Verify(user, vm.Password))
        {
            ModelState.AddModelError("", "Sai tên đăng nhập hoặc mật khẩu, hoặc tài khoản đã bị khóa.");
            return View(vm);
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName),
            new(ClaimsPrincipalExtensions.FullNameClaim, user.FullName),
            new(ClaimTypes.Role, user.Role)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

        if (!string.IsNullOrEmpty(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl))
            return LocalRedirect(vm.ReturnUrl);
        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    public IActionResult AccessDenied() => View();

    public IActionResult ChangePassword() => View(new ChangePasswordVm());

    [HttpPost]
    public async Task<IActionResult> ChangePassword(ChangePasswordVm vm)
    {
        if (!ModelState.IsValid)
            return View(vm);

        var user = await db.Users.FindAsync(User.GetUserId());
        if (user == null)
            return RedirectToAction(nameof(Login));

        if (!Passwords.Verify(user, vm.CurrentPassword))
        {
            ModelState.AddModelError(nameof(vm.CurrentPassword), "Mật khẩu hiện tại không đúng.");
            return View(vm);
        }

        user.PasswordHash = Passwords.Hash(user, vm.NewPassword);
        await db.SaveChangesAsync();
        TempData["Success"] = "Đã đổi mật khẩu.";
        return RedirectToAction("Index", "Home");
    }
}
