using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Services;
using KhoHang.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class InventoryController(AppDbContext db, StockService stock, LookupService lookups, WarehouseAccess access) : Controller
{
    /// <summary>Tồn hiện tại theo kho – vị trí – lô.</summary>
    public async Task<IActionResult> Index(int? warehouseId, string? q, bool expiringOnly = false, int page = 1)
    {
        var query = db.Inventory
            .Include(i => i.Product).ThenInclude(p => p!.Unit)
            .Include(i => i.Warehouse)
            .Include(i => i.Location)
            .Include(i => i.Lot)
            .Where(i => i.QtyOnHand > 0 || i.QtyReserved > 0);

        if (warehouseId != null)
            query = query.Where(i => i.WarehouseId == warehouseId);
        if (await access.AllowedAsync() is { } allowed)
            query = query.Where(i => allowed.Contains(i.WarehouseId));
        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = q.Trim();
            query = query.Where(i => i.Product!.Sku.Contains(k) || i.Product.Name.Contains(k) || (i.Lot != null && i.Lot.LotNo.Contains(k)));
        }
        if (expiringOnly)
        {
            var limit = DateTime.Today.AddDays(90);
            query = query.Where(i => i.Lot != null && i.Lot.ExpDate != null && i.Lot.ExpDate <= limit);
        }

        var paged = await query
            .OrderBy(i => i.Product!.Sku)
            .ThenBy(i => i.Warehouse!.Code)
            .ThenBy(i => i.Lot == null ? null : i.Lot.ExpDate)
            .ToPagedListAsync(page, 50);

        ViewBag.Warehouses = await lookups.WarehousesAsync();
        ViewBag.WarehouseId = warehouseId;
        ViewBag.Q = q;
        ViewBag.ExpiringOnly = expiringOnly;
        ViewBag.CanSeeCost = User.IsInAnyRole(Roles.CostViewers);
        return View(paged);
    }

    /// <summary>Thẻ kho: tồn đầu kỳ, từng biến động kèm số dư lũy kế, tồn cuối kỳ.</summary>
    public async Task<IActionResult> StockCard(int? productId, int? warehouseId, DateTime? from, DateTime? to)
    {
        var vm = new StockCardVm
        {
            ProductId = productId,
            WarehouseId = warehouseId,
            From = (from ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)).Date,
            To = (to ?? DateTime.Today).Date
        };

        ViewBag.Warehouses = await lookups.WarehousesAsync();
        ViewBag.Products = (await lookups.ProductOptionsAsync())
            .Select(p => new SelectListItem($"{p.Sku} - {p.Name}", p.Id.ToString()))
            .ToList();
        ViewBag.CanSeeCost = User.IsInAnyRole(Roles.CostViewers);

        if (productId == null)
            return View(vm);

        vm.Product = await db.Products.Include(p => p.Unit).FirstOrDefaultAsync(p => p.Id == productId);
        if (vm.Product == null)
            return View(vm);

        var q = db.InventoryTransactions.Where(t => t.ProductId == productId);
        if (warehouseId != null)
            q = q.Where(t => t.WarehouseId == warehouseId);
        if (await access.AllowedAsync() is { } allowed)
            q = q.Where(t => allowed.Contains(t.WarehouseId));

        vm.Opening = await q.Where(t => t.TransDate < vm.From).SumAsync(t => t.QtyChange);

        var rows = await q
            .Where(t => t.TransDate >= vm.From && t.TransDate <= vm.To)
            .OrderBy(t => t.TransDate).ThenBy(t => t.Id)
            .Select(t => new
            {
                t.TransDate, t.RefNo, t.RefType, t.RefId,
                WarehouseCode = t.Warehouse!.Code,
                LotNo = t.Lot == null ? null : t.Lot.LotNo,
                t.TransType, t.QtyChange, t.UnitCost
            })
            .ToListAsync();

        var balance = vm.Opening;
        foreach (var r in rows)
        {
            balance += r.QtyChange;
            vm.Rows.Add(new StockCardRow(
                r.TransDate, r.RefNo, r.RefType, r.RefId, r.WarehouseCode, r.LotNo, r.TransType,
                r.QtyChange > 0 ? r.QtyChange : 0,
                r.QtyChange < 0 ? -r.QtyChange : 0,
                balance, r.UnitCost));
        }

        vm.TotalIn = vm.Rows.Sum(r => r.QtyIn);
        vm.TotalOut = vm.Rows.Sum(r => r.QtyOut);
        vm.Closing = balance;
        return View(vm);
    }

    /// <summary>Tồn khả dụng của một mặt hàng trong một kho (dùng cho form phiếu xuất).</summary>
    [HttpGet]
    public async Task<IActionResult> Available(int warehouseId, int productId)
    {
        if (!await access.CanAsync(warehouseId)) return Forbid();
        var available = await stock.GetAvailableAsync(warehouseId, productId);
        return Json(new { available, text = Fmt.Num(available) });
    }
}
