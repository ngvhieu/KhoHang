using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using KhoHang.Web.Services;
using KhoHang.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class GoodsIssuesController(
    AppDbContext db, StockService stock, DocumentNumberService numbers, LookupService lookups, WarehouseAccess access) : Controller
{
    public async Task<IActionResult> Index(string? q, DocStatus? status, int? warehouseId, DateTime? from, DateTime? to, int page = 1)
    {
        var query = db.GoodsIssues.Include(x => x.Warehouse).Include(x => x.Customer).Include(x => x.CreatedByUser).AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = q.Trim();
            query = query.Where(x => x.IssueNo.Contains(k) || (x.Customer != null && x.Customer.Name.Contains(k)) || (x.Note != null && x.Note.Contains(k)));
        }
        if (status != null) query = query.Where(x => x.Status == status);
        if (warehouseId != null) query = query.Where(x => x.WarehouseId == warehouseId);
        if (await access.AllowedAsync() is { } allowed) query = query.Where(x => allowed.Contains(x.WarehouseId));
        if (from != null) query = query.Where(x => x.IssueDate >= from.Value.Date);
        if (to != null) query = query.Where(x => x.IssueDate <= to.Value.Date);

        var paged = await query.OrderByDescending(x => x.IssueDate).ThenByDescending(x => x.Id).ToPagedListAsync(page);

        ViewBag.Warehouses = await lookups.WarehousesAsync();
        ViewBag.Q = q;
        ViewBag.Status = status;
        ViewBag.WarehouseId = warehouseId;
        ViewBag.From = from;
        ViewBag.To = to;
        return View(paged);
    }

    public async Task<IActionResult> Details(long id)
    {
        if (await DeniedAsync(id)) return Forbid();
        var issue = await db.GoodsIssues
            .Include(x => x.Warehouse)
            .Include(x => x.Customer)
            .Include(x => x.CreatedByUser)
            .Include(x => x.ApprovedByUser)
            .Include(x => x.Lines.OrderBy(l => l.Id)).ThenInclude(l => l.Product).ThenInclude(p => p!.Unit)
            .Include(x => x.Lines).ThenInclude(l => l.Unit)
            .Include(x => x.Lines).ThenInclude(l => l.Location)
            .Include(x => x.Lines).ThenInclude(l => l.Allocations).ThenInclude(a => a.Inventory).ThenInclude(i => i!.Lot)
            .Include(x => x.Lines).ThenInclude(l => l.Allocations).ThenInclude(a => a.Inventory).ThenInclude(i => i!.Location)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (issue == null) return NotFound();

        // Tồn khả dụng hiện tại để người duyệt thấy trước
        if (issue.Status is DocStatus.Draft or DocStatus.Pending)
        {
            var available = new Dictionary<int, decimal>();
            foreach (var pid in issue.Lines.Select(l => l.ProductId).Distinct())
                available[pid] = await stock.GetAvailableAsync(issue.WarehouseId, pid);
            ViewBag.Available = available;
        }
        return View(issue);
    }

    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Create()
    {
        var vm = new IssueFormVm
        {
            WarehouseId = await db.Warehouses.Where(w => w.IsActive).OrderBy(w => w.Code).Select(w => w.Id).FirstOrDefaultAsync()
        };
        await LoadLookupsAsync();
        return View("Edit", vm);
    }

    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Edit(long id)
    {
        if (await DeniedAsync(id)) return Forbid();
        var x = await db.GoodsIssues.Include(i => i.Lines.OrderBy(l => l.Id)).FirstOrDefaultAsync(i => i.Id == id);
        if (x == null) return NotFound();
        if (x.Status != DocStatus.Draft)
        {
            TempData["Error"] = "Chỉ sửa được phiếu ở trạng thái Nháp.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var vm = new IssueFormVm
        {
            Id = x.Id,
            IssueNo = x.IssueNo,
            RejectReason = x.RejectReason,
            IssueDate = x.IssueDate,
            WarehouseId = x.WarehouseId,
            IssueType = x.IssueType,
            CustomerId = x.CustomerId,
            Note = x.Note,
            Lines = x.Lines.Select(l => new IssueLineVm
            {
                ProductId = l.ProductId,
                UnitId = l.UnitId,
                LocationId = l.LocationId,
                Qty = l.Qty,
                UnitPrice = l.UnitPrice
            }).ToList()
        };
        await LoadLookupsAsync();
        return View(vm);
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Save(IssueFormVm vm, string? command)
    {
        foreach (var key in ModelState.Keys.Where(k => k.StartsWith("Lines", StringComparison.Ordinal)).ToList())
            ModelState.Remove(key);
        vm.Lines = vm.Lines.Where(l => l.ProductId > 0).ToList();
        if (!await access.CanAsync(vm.WarehouseId) || (vm.Id != 0 && await DeniedAsync(vm.Id))) return Forbid();
        var units = await ValidateAsync(vm);

        if (!ModelState.IsValid)
        {
            await LoadLookupsAsync();
            return View("Edit", vm);
        }

        GoodsIssue issue;
        if (vm.Id == 0)
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            issue = new GoodsIssue
            {
                IssueNo = await numbers.NextAsync("PX", vm.IssueDate),
                Status = DocStatus.Draft,
                CreatedById = User.GetUserId()
            };
            MapHeader(vm, issue);
            issue.Lines = MapLines(vm, units);
            db.GoodsIssues.Add(issue);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        else
        {
            var existing = await db.GoodsIssues.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == vm.Id);
            if (existing == null) return NotFound();
            if (existing.Status != DocStatus.Draft)
            {
                TempData["Error"] = "Phiếu không còn ở trạng thái Nháp nên không sửa được.";
                return RedirectToAction(nameof(Details), new { id = vm.Id });
            }

            issue = existing;
            MapHeader(vm, issue);
            db.GoodsIssueLines.RemoveRange(issue.Lines);
            foreach (var line in MapLines(vm, units))
            {
                line.IssueId = issue.Id;
                db.GoodsIssueLines.Add(line);
            }
            await db.SaveChangesAsync();
        }

        TempData["Success"] = $"Đã lưu phiếu {issue.IssueNo}.";
        if (command == "submit")
            await RunAsync(() => stock.SubmitIssueAsync(issue.Id), $"Đã lưu và gửi duyệt phiếu {issue.IssueNo}.");

        return RedirectToAction(nameof(Details), new { id = issue.Id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Submit(long id)
    {
        if (await DeniedAsync(id)) return Forbid();
        await RunAsync(() => stock.SubmitIssueAsync(id), "Đã gửi duyệt phiếu.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Approve(long id)
    {
        if (await DeniedAsync(id)) return Forbid();
        await RunAsync(() => stock.ApproveIssueAsync(id, User.GetUserId(), User.IsInRole(Roles.Admin)),
            "Đã duyệt phiếu và giữ chỗ hàng.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Reject(long id, string? reason)
    {
        if (await DeniedAsync(id)) return Forbid();
        await RunAsync(() => stock.RejectIssueAsync(id, reason), "Đã trả phiếu về Nháp.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Post(long id)
    {
        if (await DeniedAsync(id)) return Forbid();
        await RunAsync(() => stock.PostIssueAsync(id, User.GetUserId()), "Đã ghi sổ: tồn kho đã được trừ.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Cancel(long id)
    {
        if (await DeniedAsync(id)) return Forbid();
        await RunAsync(() => stock.CancelIssueAsync(id), "Đã hủy phiếu.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Delete(long id)
    {
        if (await DeniedAsync(id)) return Forbid();
        if (await RunAsync(() => stock.DeleteIssueAsync(id), "Đã xóa phiếu nháp."))
            return RedirectToAction(nameof(Index));
        return RedirectToAction(nameof(Details), new { id });
    }

    // ------------------------------------------------------------------

    /// <summary>Phiếu không tồn tại hoặc thuộc kho người dùng không được giao.</summary>
    private async Task<bool> DeniedAsync(long id)
    {
        var wh = await db.GoodsIssues.Where(d => d.Id == id).Select(d => (int?)d.WarehouseId).FirstOrDefaultAsync();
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

    private async Task<Func<int, int?, (int? UnitId, decimal Rate)?>> ValidateAsync(IssueFormVm vm)
    {
        var units = await lookups.UnitResolverAsync(vm.Lines.Select(l => l.ProductId));
        if (vm.Lines.Count == 0)
            ModelState.AddModelError("", "Phiếu phải có ít nhất một dòng hàng.");
        if (vm.IssueType == IssueType.Sale && vm.CustomerId == null)
            ModelState.AddModelError(nameof(vm.CustomerId), "Phiếu xuất bán hàng phải chọn khách hàng.");

        var productIds = vm.Lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var locationIds = await db.Locations.Where(l => l.WarehouseId == vm.WarehouseId).Select(l => l.Id).ToListAsync();

        for (var i = 0; i < vm.Lines.Count; i++)
        {
            var l = vm.Lines[i];
            var n = i + 1;
            if (!products.TryGetValue(l.ProductId, out var p))
            {
                ModelState.AddModelError("", $"Dòng {n}: mặt hàng không tồn tại.");
                continue;
            }
            if (units(l.ProductId, l.UnitId) == null)
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): đơn vị tính không thuộc mặt hàng này.");
            if (l.Qty <= 0)
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): số lượng phải lớn hơn 0.");
            if (l.UnitPrice < 0)
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): đơn giá không được âm.");
            if (l.LocationId != null && !locationIds.Contains(l.LocationId.Value))
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): vị trí không thuộc kho đã chọn.");
        }

        // Cảnh báo sớm nếu tổng số lượng vượt tồn khả dụng (kiểm tra chính thức khi duyệt)
        foreach (var g in vm.Lines.Where(l => products.ContainsKey(l.ProductId)).GroupBy(l => l.ProductId))
        {
            var available = await stock.GetAvailableAsync(vm.WarehouseId, g.Key);
            var need = g.Sum(l => l.Qty * (units(l.ProductId, l.UnitId)?.Rate ?? 1));
            if (need > available)
            {
                var p = products[g.Key];
                ModelState.AddModelError("", $"{p.Sku} - {p.Name}: cần {Fmt.Num(need)} nhưng tồn khả dụng chỉ còn {Fmt.Num(available)}.");
            }
        }
        return units;
    }

    private static void MapHeader(IssueFormVm vm, GoodsIssue x)
    {
        x.IssueDate = vm.IssueDate.Date;
        x.WarehouseId = vm.WarehouseId;
        x.IssueType = vm.IssueType;
        x.CustomerId = vm.CustomerId;
        x.Note = vm.Note?.Trim();
    }

    private static List<GoodsIssueLine> MapLines(IssueFormVm vm, Func<int, int?, (int? UnitId, decimal Rate)?> units) =>
        vm.Lines.Select(l => new GoodsIssueLine
        {
            ProductId = l.ProductId,
            UnitId = units(l.ProductId, l.UnitId)!.Value.UnitId,
            ConversionRate = units(l.ProductId, l.UnitId)!.Value.Rate,
            LocationId = l.LocationId,
            Qty = l.Qty,
            UnitPrice = l.UnitPrice
        }).ToList();

    private async Task LoadLookupsAsync()
    {
        ViewBag.Warehouses = await lookups.WarehousesAsync();
        ViewBag.Customers = await lookups.CustomersAsync();
        ViewBag.Products = await lookups.ProductOptionsAsync();
        ViewBag.ProductUnits = await lookups.ProductUnitsAsync();
        ViewBag.Locations = await lookups.LocationOptionsAsync();
    }
}
