using KhoHang.Web.Data;
using KhoHang.Web.Models;
using KhoHang.Web.Services;
using KhoHang.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class HomeController(AppDbContext db, WarehouseAccess access) : Controller
{
    public async Task<IActionResult> Index()
    {
        // Người dùng được giao kho chỉ thấy số liệu của các kho đó
        var wh = await access.AllowedAsync();
        var vm = new DashboardVm
        {
            ProductCount = await db.Products.CountAsync(p => p.IsActive),
            StockValue = await db.Inventory.Where(i => wh == null || wh.Contains(i.WarehouseId)).SumAsync(i => i.QtyOnHand * i.Product!.AvgCost),
            PendingCount = await db.GoodsReceipts.CountAsync(r => r.Status == DocStatus.Pending && (wh == null || wh.Contains(r.WarehouseId)))
                           + await db.GoodsIssues.CountAsync(x => x.Status == DocStatus.Pending && (wh == null || wh.Contains(x.WarehouseId)))
                           + await db.StockTransfers.CountAsync(x => x.Status == DocStatus.Pending && (wh == null || wh.Contains(x.FromWarehouseId)))
                           + await db.StockCounts.CountAsync(x => x.Status == CountStatus.Pending && (wh == null || wh.Contains(x.WarehouseId))),
            ApprovedCount = await db.GoodsReceipts.CountAsync(r => r.Status == DocStatus.Approved && (wh == null || wh.Contains(r.WarehouseId)))
                            + await db.GoodsIssues.CountAsync(x => x.Status == DocStatus.Approved && (wh == null || wh.Contains(x.WarehouseId)))
                            + await db.StockTransfers.CountAsync(x => (x.Status == DocStatus.Approved || x.Status == DocStatus.InTransit) && (wh == null || wh.Contains(x.FromWarehouseId) || wh.Contains(x.ToWarehouseId)))
        };

        var low = await db.Products
            .Where(p => p.IsActive && p.MinStock > 0)
            .Select(p => new
            {
                p.Id,
                p.Sku,
                p.Name,
                UnitName = p.Unit!.Name,
                p.MinStock,
                OnHand = db.Inventory.Where(i => i.ProductId == p.Id).Sum(i => (decimal?)i.QtyOnHand) ?? 0
            })
            .Where(x => x.OnHand < x.MinStock)
            .OrderBy(x => x.OnHand / x.MinStock)
            .Take(10)
            .ToListAsync();
        vm.LowStock = low.Select(x => new LowStockRow(x.Id, x.Sku, x.Name, x.UnitName, x.MinStock, x.OnHand)).ToList();

        var limit = DateTime.Today.AddDays(30);
        var expiring = await db.Inventory
            .Where(i => i.QtyOnHand > 0 && i.Lot != null && i.Lot.ExpDate != null && i.Lot.ExpDate <= limit && (wh == null || wh.Contains(i.WarehouseId)))
            .OrderBy(i => i.Lot!.ExpDate)
            .Take(10)
            .Select(i => new { i.Product!.Sku, i.Product.Name, WarehouseCode = i.Warehouse!.Code, i.Lot!.LotNo, i.Lot.ExpDate, i.QtyOnHand })
            .ToListAsync();
        vm.Expiring = expiring.Select(x => new ExpiringRow(x.Sku, x.Name, x.WarehouseCode, x.LotNo, x.ExpDate!.Value, x.QtyOnHand)).ToList();

        var recent = await db.InventoryTransactions
            .Where(t => wh == null || wh.Contains(t.WarehouseId))
            .OrderByDescending(t => t.Id)
            .Take(10)
            .Select(t => new { t.TransDate, t.RefNo, t.RefType, t.RefId, t.Product!.Sku, t.Product.Name, t.QtyChange })
            .ToListAsync();
        vm.Recent = recent.Select(x => new RecentTransRow(x.TransDate, x.RefNo, x.RefType, x.RefId, x.Sku, x.Name, x.QtyChange)).ToList();

        // Biến động nhập / xuất 30 ngày (không tính chuyển kho hay điều chỉnh)
        var today = DateTime.Today;
        var fromDate = today.AddDays(-29);
        var daily = await db.InventoryTransactions
            .Where(t => t.TransDate >= fromDate && (t.TransType == TransType.Receipt || t.TransType == TransType.Issue) && (wh == null || wh.Contains(t.WarehouseId)))
            .GroupBy(t => new { t.TransDate, t.TransType })
            .Select(g => new { g.Key.TransDate, g.Key.TransType, Qty = g.Sum(t => t.QtyChange) })
            .ToListAsync();
        vm.Daily = Enumerable.Range(0, 30).Select(i => fromDate.AddDays(i)).Select(d => new DailyMoveRow(
            d,
            daily.Where(x => x.TransDate == d && x.TransType == TransType.Receipt).Sum(x => x.Qty),
            -daily.Where(x => x.TransDate == d && x.TransType == TransType.Issue).Sum(x => x.Qty))).ToList();

        // Top hàng xuất nhiều 30 ngày
        var top = await db.InventoryTransactions
            .Where(t => t.TransDate >= fromDate && t.TransType == TransType.Issue && (wh == null || wh.Contains(t.WarehouseId)))
            .GroupBy(t => t.ProductId)
            .Select(g => new { ProductId = g.Key, Qty = -g.Sum(t => t.QtyChange) })
            .OrderByDescending(x => x.Qty)
            .Take(5)
            .ToListAsync();
        var topIds = top.Select(x => x.ProductId).ToList();
        var topProducts = await db.Products.Where(p => topIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Sku, p.Name, UnitName = p.Unit!.Name }).ToDictionaryAsync(p => p.Id);
        vm.TopIssued = top.Select(x => new TopProductRow(x.ProductId, topProducts[x.ProductId].Sku, topProducts[x.ProductId].Name,
            topProducts[x.ProductId].UnitName, x.Qty)).ToList();

        vm.TodayDocs = await db.GoodsReceipts.CountAsync(x => x.ReceiptDate == today && x.Status != DocStatus.Cancelled && (wh == null || wh.Contains(x.WarehouseId)))
                       + await db.GoodsIssues.CountAsync(x => x.IssueDate == today && x.Status != DocStatus.Cancelled && (wh == null || wh.Contains(x.WarehouseId)))
                       + await db.StockTransfers.CountAsync(x => x.TransferDate == today && x.Status != DocStatus.Cancelled && (wh == null || wh.Contains(x.FromWarehouseId)));
        vm.InTransitCount = await db.StockTransfers.CountAsync(x => x.Status == DocStatus.InTransit && (wh == null || wh.Contains(x.FromWarehouseId) || wh.Contains(x.ToWarehouseId)));

        // Việc cần làm: phiếu đang chờ một bước xử lý tiếp theo
        var tasks = new List<TaskRow>();
        tasks.AddRange((await db.GoodsReceipts.Where(x => (x.Status == DocStatus.Pending || x.Status == DocStatus.Approved) && (wh == null || wh.Contains(x.WarehouseId)))
                .OrderBy(x => x.Id).Take(8).Select(x => new { x.Id, x.ReceiptNo, x.Status, x.ReceiptDate, W = x.Warehouse!.Code }).ToListAsync())
            .Select(x => new TaskRow("GoodsReceipts", x.Id, x.ReceiptNo, "Phiếu nhập", x.Status == DocStatus.Pending ? "Chờ duyệt" : "Chờ ghi sổ",
                x.W, x.ReceiptDate, "bi-box-arrow-in-down", x.Status == DocStatus.Pending)));
        tasks.AddRange((await db.GoodsIssues.Where(x => (x.Status == DocStatus.Pending || x.Status == DocStatus.Approved) && (wh == null || wh.Contains(x.WarehouseId)))
                .OrderBy(x => x.Id).Take(8).Select(x => new { x.Id, x.IssueNo, x.Status, x.IssueDate, W = x.Warehouse!.Code }).ToListAsync())
            .Select(x => new TaskRow("GoodsIssues", x.Id, x.IssueNo, "Phiếu xuất", x.Status == DocStatus.Pending ? "Chờ duyệt" : "Chờ ghi sổ",
                x.W, x.IssueDate, "bi-box-arrow-up", x.Status == DocStatus.Pending)));
        tasks.AddRange((await db.StockTransfers
                .Where(x => (x.Status == DocStatus.Pending || x.Status == DocStatus.Approved || x.Status == DocStatus.InTransit) && (wh == null || wh.Contains(x.FromWarehouseId) || wh.Contains(x.ToWarehouseId)))
                .OrderBy(x => x.Id).Take(8)
                .Select(x => new { x.Id, x.TransferNo, x.Status, x.TransferDate, F = x.FromWarehouse!.Code, T = x.ToWarehouse!.Code }).ToListAsync())
            .Select(x => new TaskRow("StockTransfers", x.Id, x.TransferNo, "Chuyển kho",
                x.Status switch { DocStatus.Pending => "Chờ duyệt", DocStatus.Approved => "Chờ xuất hàng", _ => "Chờ kho đến nhận" },
                x.F + " \u2192 " + x.T, x.TransferDate, "bi-arrow-left-right", x.Status == DocStatus.Pending)));
        tasks.AddRange((await db.StockCounts.Where(x => (x.Status == CountStatus.Counting || x.Status == CountStatus.Pending) && (wh == null || wh.Contains(x.WarehouseId)))
                .OrderBy(x => x.Id).Take(8).Select(x => new { x.Id, x.CountNo, x.Status, x.CountDate, W = x.Warehouse!.Code }).ToListAsync())
            .Select(x => new TaskRow("StockCounts", x.Id, x.CountNo, "Kiểm kê", x.Status == CountStatus.Pending ? "Chờ duyệt" : "Đang đếm",
                x.W, x.CountDate, "bi-clipboard-check", x.Status == CountStatus.Pending)));
        vm.Tasks = tasks.OrderByDescending(t => t.NeedsApproval).ThenBy(t => t.Date).Take(8).ToList();
        vm.TaskTotal = tasks.Count;

        return View(vm);
    }

    /// <summary>Tìm nhanh trên thanh đầu trang: số phiếu thì mở phiếu, mã hàng/mã vạch thì mở thẻ kho, còn lại tìm trong danh mục.</summary>
    public async Task<IActionResult> Search(string? q)
    {
        var k = q?.Trim() ?? "";
        if (k.Length == 0) return RedirectToAction(nameof(Index));
        var upper = k.ToUpperInvariant();

        if (upper.StartsWith("PN-") && await db.GoodsReceipts.Where(x => x.ReceiptNo == upper).Select(x => (long?)x.Id).FirstOrDefaultAsync() is { } gr)
            return RedirectToAction("Details", "GoodsReceipts", new { id = gr });
        if (upper.StartsWith("PX-") && await db.GoodsIssues.Where(x => x.IssueNo == upper).Select(x => (long?)x.Id).FirstOrDefaultAsync() is { } gi)
            return RedirectToAction("Details", "GoodsIssues", new { id = gi });
        if (upper.StartsWith("CK-") && await db.StockTransfers.Where(x => x.TransferNo == upper).Select(x => (long?)x.Id).FirstOrDefaultAsync() is { } tr)
            return RedirectToAction("Details", "StockTransfers", new { id = tr });
        if (upper.StartsWith("KK-") && await db.StockCounts.Where(x => x.CountNo == upper).Select(x => (long?)x.Id).FirstOrDefaultAsync() is { } kk)
            return RedirectToAction("Details", "StockCounts", new { id = kk });
        if (upper.StartsWith("DC-") && await db.StockAdjustments.Where(x => x.AdjustmentNo == upper).Select(x => (long?)x.Id).FirstOrDefaultAsync() is { } dc)
            return RedirectToAction("Details", "StockAdjustments", new { id = dc });

        var productId = await db.Products.Where(p => p.Sku == k || p.Barcode == k).Select(p => (int?)p.Id).FirstOrDefaultAsync()
                        ?? await db.ProductUnits.Where(u => u.Barcode == k).Select(u => (int?)u.ProductId).FirstOrDefaultAsync();
        if (productId != null)
            return RedirectToAction("StockCard", "Inventory", new { productId });

        return RedirectToAction("Index", "Products", new { q = k });
    }

    [AllowAnonymous]
    public IActionResult Error() => View();
}
