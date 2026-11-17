using System.Globalization;
using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using KhoHang.Web.Services;
using KhoHang.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class StockCountsController(AppDbContext db, StockCountService counts, LookupService lookups, WarehouseAccess access) : Controller
{
    public async Task<IActionResult> Index(CountStatus? status, int? warehouseId, int page = 1)
    {
        var query = db.StockCounts
            .Include(x => x.Warehouse).Include(x => x.Location).Include(x => x.Category).Include(x => x.CreatedByUser)
            .AsQueryable();
        if (status != null) query = query.Where(x => x.Status == status);
        if (warehouseId != null) query = query.Where(x => x.WarehouseId == warehouseId);
        if (await access.AllowedAsync() is { } allowed) query = query.Where(x => allowed.Contains(x.WarehouseId));

        var paged = await query.OrderByDescending(x => x.CountDate).ThenByDescending(x => x.Id).ToPagedListAsync(page);

        // Thống kê nhanh số dòng / số dòng lệch cho từng đợt trên trang
        var ids = paged.Items.Select(x => x.Id).ToList();
        ViewBag.Stats = await db.StockCountLines
            .Where(l => ids.Contains(l.CountId))
            .GroupBy(l => l.CountId)
            .Select(g => new
            {
                g.Key,
                Total = g.Count(),
                Counted = g.Count(l => l.CountedQty != null),
                Diff = g.Count(l => l.CountedQty != null && l.CountedQty != l.SystemQty)
            })
            .ToDictionaryAsync(x => x.Key, x => (x.Total, x.Counted, x.Diff));

        ViewBag.Warehouses = await lookups.WarehousesAsync();
        ViewBag.Status = status;
        ViewBag.WarehouseId = warehouseId;
        return View(paged);
    }

    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Create()
    {
        var vm = new CountCreateVm
        {
            WarehouseId = await db.Warehouses.Where(w => w.IsActive).OrderBy(w => w.Code).Select(w => w.Id).FirstOrDefaultAsync()
        };
        await LoadCreateLookupsAsync();
        return View(vm);
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Create(CountCreateVm vm)
    {
        if (!await access.CanAsync(vm.WarehouseId)) return Forbid();
        if (ModelState.IsValid)
        {
            try
            {
                var count = await counts.OpenAsync(vm.CountDate, vm.WarehouseId, vm.LocationId, vm.CategoryId, vm.Note, User.GetUserId());
                TempData["Success"] = $"Đã mở đợt kiểm kê {count.CountNo} với {count.Lines.Count} dòng tồn sổ sách. Nhập/xuất trong phạm vi tạm khóa cho tới khi đợt hoàn tất.";
                return RedirectToAction(nameof(Details), new { id = count.Id });
            }
            catch (BusinessException ex)
            {
                ModelState.AddModelError("", ex.Message);
            }
        }
        await LoadCreateLookupsAsync();
        return View(vm);
    }

    public async Task<IActionResult> Details(long id, bool diffOnly = false)
    {
        if (await DeniedAsync(id)) return Forbid();
        var count = await db.StockCounts
            .Include(x => x.Warehouse).Include(x => x.Location).Include(x => x.Category)
            .Include(x => x.CreatedByUser).Include(x => x.SubmittedByUser).Include(x => x.ApprovedByUser)
            .Include(x => x.Adjustment)
            .Include(x => x.Lines).ThenInclude(l => l.Product).ThenInclude(p => p!.Unit)
            .Include(x => x.Lines).ThenInclude(l => l.Location)
            .Include(x => x.Lines).ThenInclude(l => l.Lot)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (count == null) return NotFound();

        count.Lines = count.Lines
            .OrderBy(l => l.Location?.Code ?? "~")
            .ThenBy(l => l.Product?.Sku)
            .ThenBy(l => l.Lot?.LotNo)
            .ToList();

        ViewBag.DiffOnly = diffOnly;
        if (count.Status == CountStatus.Counting)
        {
            ViewBag.Products = await lookups.ProductOptionsAsync();
            ViewBag.Locations = (await lookups.LocationOptionsAsync()).Where(l => l.WarehouseId == count.WarehouseId).ToList();
        }
        if (count.Adjustment != null || count.Status == CountStatus.Pending)
        {
            var pids = count.Lines.Select(l => l.ProductId).Distinct().ToList();
            ViewBag.Costs = await db.Products.Where(p => pids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.AvgCost);
        }
        return View(count);
    }

    /// <summary>Lưu số đếm. Form gửi counted[lineId] = số (để trống = chưa đếm).</summary>
    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> SaveCounts(long id, Dictionary<long, string?>? counted, string? command)
    {
        if (await DeniedAsync(id)) return Forbid();
        var parsed = new Dictionary<long, decimal?>();
        foreach (var (lineId, text) in counted ?? new())
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                parsed[lineId] = null;
                continue;
            }
            if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var qty))
            {
                TempData["Error"] = $"Số đếm '{text}' không hợp lệ.";
                return RedirectToAction(nameof(Details), new { id });
            }
            parsed[lineId] = qty;
        }

        if (await RunAsync(() => counts.SaveCountsAsync(id, parsed), "Đã lưu số đếm.") && command == "submit")
            await RunAsync(() => counts.SubmitAsync(id, User.GetUserId()), "Đã lưu số đếm và gửi duyệt.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> AddLine(CountAddLineVm vm)
    {
        if (await DeniedAsync(vm.CountId)) return Forbid();
        await RunAsync(() => counts.AddLineAsync(vm.CountId, vm.ProductId, vm.LocationId, vm.LotNo, vm.ExpDate, vm.CountedQty),
            "Đã thêm dòng hàng phát hiện khi đếm.");
        return RedirectToAction(nameof(Details), new { id = vm.CountId });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> RemoveLine(long id, long lineId)
    {
        if (await DeniedAsync(id)) return Forbid();
        await RunAsync(() => counts.RemoveAddedLineAsync(id, lineId), "Đã xóa dòng.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Approve(long id)
    {
        if (await DeniedAsync(id)) return Forbid();
        try
        {
            var adj = await counts.ApproveAsync(id, User.GetUserId());
            TempData["Success"] = adj == null
                ? "Đã duyệt kiểm kê: không có chênh lệch, tồn kho giữ nguyên. Đã mở khóa nhập/xuất."
                : $"Đã duyệt kiểm kê và ghi sổ phiếu điều chỉnh {adj.AdjustmentNo}. Đã mở khóa nhập/xuất.";
        }
        catch (BusinessException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Reject(long id, string? reason)
    {
        if (await DeniedAsync(id)) return Forbid();
        await RunAsync(() => counts.RejectAsync(id, reason), "Đã trả đợt kiểm kê về để đếm lại.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Cancel(long id)
    {
        if (await DeniedAsync(id)) return Forbid();
        await RunAsync(() => counts.CancelAsync(id), "Đã hủy đợt kiểm kê và mở khóa nhập/xuất.");
        return RedirectToAction(nameof(Details), new { id });
    }

    // ------------------------------------------------------------------

    private async Task<bool> DeniedAsync(long id)
    {
        var wh = await db.StockCounts.Where(d => d.Id == id).Select(d => (int?)d.WarehouseId).FirstOrDefaultAsync();
        return wh != null && !await access.CanAsync(wh.Value);
    }

    private async Task<bool> RunAsync(Func<Task> action, string successMessage)
    {
        try
        {
            await action();
            TempData["Success"] = successMessage;
            return true;
        }
        catch (BusinessException ex)
        {
            TempData["Error"] = ex.Message;
            return false;
        }
    }

    private async Task LoadCreateLookupsAsync()
    {
        ViewBag.Warehouses = await lookups.WarehousesAsync();
        ViewBag.Categories = await lookups.CategoriesAsync();
        ViewBag.Locations = await lookups.LocationOptionsAsync();
    }
}

public class StockAdjustmentsController(AppDbContext db, WarehouseAccess access) : Controller
{
    public async Task<IActionResult> Details(long id)
    {
        var adj = await db.StockAdjustments
            .Include(x => x.Warehouse).Include(x => x.CreatedByUser)
            .Include(x => x.Lines).ThenInclude(l => l.Product).ThenInclude(p => p!.Unit)
            .Include(x => x.Lines).ThenInclude(l => l.Location)
            .Include(x => x.Lines).ThenInclude(l => l.Lot)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (adj == null) return NotFound();
        if (!await access.CanAsync(adj.WarehouseId)) return Forbid();

        ViewBag.CountNo = adj.StockCountId == null ? null
            : await db.StockCounts.Where(c => c.Id == adj.StockCountId).Select(c => c.CountNo).FirstOrDefaultAsync();
        return View(adj);
    }
}
