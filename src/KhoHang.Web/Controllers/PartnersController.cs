using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

/// <summary>Phần dùng chung cho Nhà cung cấp và Khách hàng (cùng cấu trúc, cùng giao diện).</summary>
public abstract class PartnerControllerBase<T>(AppDbContext db) : Controller where T : PartnerBase, new()
{
    protected abstract string Title { get; }
    protected abstract string CodePrefix { get; }

    private const string IndexView = "~/Views/Partners/Index.cshtml";
    private const string EditView = "~/Views/Partners/Edit.cshtml";

    public async Task<IActionResult> Index(string? q, int page = 1)
    {
        var query = db.Set<T>().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = q.Trim();
            query = query.Where(p => p.Code.Contains(k) || p.Name.Contains(k) || (p.Phone != null && p.Phone.Contains(k)));
        }

        var paged = await query.OrderBy(p => p.Name).ToPagedListAsync(page);
        var model = new PagedList<PartnerBase>(paged.Items.Cast<PartnerBase>().ToList(), paged.Page, paged.PageSize, paged.Total);

        ViewBag.Title = Title;
        ViewBag.Q = q;
        return View(IndexView, model);
    }

    [Authorize(Roles = Roles.PartnerEditors)]
    public async Task<IActionResult> Create()
    {
        ViewBag.Title = Title;
        var next = await db.Set<T>().CountAsync() + 1;
        return View(EditView, new T { Code = $"{CodePrefix}{next:D3}" });
    }

    [Authorize(Roles = Roles.PartnerEditors)]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await db.Set<T>().FindAsync(id);
        if (p == null) return NotFound();
        ViewBag.Title = Title;
        return View(EditView, p);
    }

    [HttpPost]
    [Authorize(Roles = Roles.PartnerEditors)]
    public async Task<IActionResult> Save(T model)
    {
        model.Code = (model.Code ?? "").Trim().ToUpperInvariant();
        if (await db.Set<T>().AnyAsync(p => p.Code == model.Code && p.Id != model.Id))
            ModelState.AddModelError(nameof(model.Code), "Mã đã tồn tại.");

        if (!ModelState.IsValid)
        {
            ViewBag.Title = Title;
            return View(EditView, model);
        }

        T entity;
        if (model.Id == 0)
        {
            entity = new T();
            db.Set<T>().Add(entity);
        }
        else
        {
            entity = await db.Set<T>().FindAsync(model.Id) ?? throw new BusinessException("Không tìm thấy đối tác.");
        }

        entity.Code = model.Code;
        entity.Name = model.Name.Trim();
        entity.TaxCode = model.TaxCode?.Trim();
        entity.Phone = model.Phone?.Trim();
        entity.Email = model.Email?.Trim();
        entity.Address = model.Address?.Trim();
        entity.IsActive = model.IsActive;

        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã lưu {entity.Name}.";
        return RedirectToAction(nameof(Index));
    }
}

public class SuppliersController(AppDbContext db) : PartnerControllerBase<Supplier>(db)
{
    protected override string Title => "Nhà cung cấp";
    protected override string CodePrefix => "NCC";
}

public class CustomersController(AppDbContext db) : PartnerControllerBase<Customer>(db)
{
    protected override string Title => "Khách hàng";
    protected override string CodePrefix => "KH";
}
