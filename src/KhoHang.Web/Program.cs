using System.Globalization;
using KhoHang.Web.Data;
using KhoHang.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    // Không tự coi thuộc tính tham chiếu non-nullable (navigation) là bắt buộc khi bind form
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;

    var m = options.ModelBindingMessageProvider;
    m.SetValueMustNotBeNullAccessor(v => $"Giá trị '{v}' không hợp lệ.");
    m.SetAttemptedValueIsInvalidAccessor((v, f) => $"Giá trị '{v}' của trường {f} không hợp lệ.");
    m.SetValueIsInvalidAccessor(v => $"Giá trị '{v}' không hợp lệ.");
    m.SetMissingBindRequiredValueAccessor(f => $"Thiếu giá trị cho trường {f}.");
    m.SetValueMustBeANumberAccessor(f => $"Trường {f} phải là số.");
    m.SetNonPropertyValueMustBeANumberAccessor(() => "Giá trị phải là số.");
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

// Mọi trang đều yêu cầu đăng nhập, trừ trang có [AllowAnonymous]
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<WarehouseAccess>();
builder.Services.AddScoped<DocumentNumberService>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<LookupService>();
builder.Services.AddScoped<TransferService>();
builder.Services.AddScoped<StockCountService>();
builder.Services.AddScoped<ReportService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await DbSeeder.SeedAsync(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Dữ liệu gửi lên dùng dấu chấm thập phân (input type=number); phần hiển thị định dạng kiểu Việt Nam qua lớp Fmt
var invariant = CultureInfo.InvariantCulture;
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(invariant),
    SupportedCultures = [invariant],
    SupportedUICultures = [invariant],
    RequestCultureProviders = []
});

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
