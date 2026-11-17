using System.Globalization;
using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using KhoHang.Web.Services;
using KhoHang.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class StockTransfersController(
    AppDbContext db, TransferService transfers, StockService stock, DocumentNumberService numbers, LookupService lookups, WarehouseAccess access) : Controller
{
    public async Task<IActionResult> Index(string? q, DocStatus? status, int? warehouseId, DateTime? from, DateTime? to, int page = 1)
    {
        var query = db.StockTransfers
            .Include(x => x.FromWarehouse).Include(x => x.ToWarehouse).Include(x => x.CreatedByUser)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = q.Trim();
            query = query.Where(x => x.TransferNo.Contains(k) || (x.Note != null && x.Note.Contains(k)));
        }
        if (status != null) query = query.Where(x => x.Status == status);
        if (warehouseId != null) query = query.Where(x => x.FromWarehouseId == warehouseId || x.ToWarehouseId == warehouseId);
        if (await access.AllowedAsync() is { } allowed)
            query = query.Where(x => allowed.Contains(x.FromWarehouseId) || allowed.Contains(x.ToWarehouseId));
        if (from != null) query = query.Where(x => x.TransferDate >= from.Value.Date);
        if (to != null) query = query.Where(x => x.TransferDate <= to.Value.Date);

        var paged = await query.OrderByDescending(x => x.TransferDate).ThenByDescending(x => x.Id).ToPagedListAsync(page);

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
        if (await DeniedAsync(id, Side.Any)) return Forbid();
        var t = await db.StockTransfers
            .Include(x => x.FromWarehouse).Include(x => x.ToWarehouse)
            .Include(x => x.CreatedByUser).Include(x => x.ApprovedByUser)
            .Include(x => x.ShippedByUser).Include(x => x.ReceivedByUser)
            .Include(x => x.Lines.OrderBy(l => l.Id)).ThenInclude(l => l.Product).ThenInclude(p => p!.Unit)
            .Include(x => x.Lines).ThenInclude(l => l.Unit)
            .Include(x => x.Lines).ThenInclude(l => l.FromLocation)
            .Include(x => x.Lines).ThenInclude(l => l.ToLocation)
            .Include(x => x.Lines).ThenInclude(l => l.Allocations).ThenInclude(a => a.Lot)
            .Include(x => x.Lines).ThenInclude(l => l.Allocations).ThenInclude(a => a.Inventory).ThenInclude(i => i!.Location)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();

        if (t.Status is DocStatus.Draft or DocStatus.Pending)
        {
            var available = new Dictionary<int, decimal>();
            foreach (var pid in t.Lines.Select(l => l.ProductId).Distinct())
                available[pid] = await stock.GetAvailableAsync(t.FromWarehouseId, pid);
            ViewBag.Available = available;
        }
        return View(t);
    }

    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Create()
    {
        var ids = await db.Warehouses.Where(w => w.IsActive).OrderBy(w => w.Code).Select(w => w.Id).Take(2).ToListAsync();
        var vm = new TransferFormVm
        {
            FromWarehouseId = ids.FirstOrDefault(),
            ToWarehouseId = ids.Count > 1 ? ids[1] : ids.FirstOrDefault()
        };
        await LoadLookupsAsync();
        return View("Edit", vm);
    }

    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Edit(long id)
    {
        if (await DeniedAsync(id, Side.From)) return Forbid();
        var t = await db.StockTransfers.Include(x => x.Lines.OrderBy(l => l.Id)).FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        if (t.Status != DocStatus.Draft)
        {
            TempData["Error"] = "Chỉ sửa được phiếu ở trạng thái Nháp.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var vm = new TransferFormVm
        {
            Id = t.Id,
            TransferNo = t.TransferNo,
            RejectReason = t.RejectReason,
            TransferDate = t.TransferDate,
            FromWarehouseId = t.FromWarehouseId,
            ToWarehouseId = t.ToWarehouseId,
            Note = t.Note,
            Lines = t.Lines.Select(l => new TransferLineVm
            {
                ProductId = l.ProductId,
                UnitId = l.UnitId,
                FromLocationId = l.FromLocationId,
                ToLocationId = l.ToLocationId,
                Qty = l.Qty
            }).ToList()
        };
        await LoadLookupsAsync();
        return View(vm);
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Save(TransferFormVm vm, string? command)
    {
        foreach (var key in ModelState.Keys.Where(k => k.StartsWith("Lines", StringComparison.Ordinal)).ToList())
            ModelState.Remove(key);
        vm.Lines = vm.Lines.Where(l => l.ProductId > 0).ToList();
        if (!await access.CanAsync(vm.FromWarehouseId) || (vm.Id != 0 && await DeniedAsync(vm.Id, Side.From))) return Forbid();
        var units = await ValidateAsync(vm);

        if (!ModelState.IsValid)
        {
            await LoadLookupsAsync();
            return View("Edit", vm);
        }

        StockTransfer t;
        if (vm.Id == 0)
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            t = new StockTransfer
            {
                TransferNo = await numbers.NextAsync("CK", vm.TransferDate),
                Status = DocStatus.Draft,
                CreatedById = User.GetUserId()
            };
            MapHeader(vm, t);
            t.Lines = MapLines(vm, units);
            db.StockTransfers.Add(t);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        else
        {
            var existing = await db.StockTransfers.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == vm.Id);
            if (existing == null) return NotFound();
            if (existing.Status != DocStatus.Draft)
            {
                TempData["Error"] = "Phiếu không còn ở trạng thái Nháp nên không sửa được.";
                return RedirectToAction(nameof(Details), new { id = vm.Id });
            }

            t = existing;
            MapHeader(vm, t);
            db.StockTransferLines.RemoveRange(t.Lines);
            foreach (var line in MapLines(vm, units))
            {
                line.TransferId = t.Id;
                db.StockTransferLines.Add(line);
            }
            await db.SaveChangesAsync();
        }

        TempData["Success"] = $"Đã lưu phiếu {t.TransferNo}.";
        if (command == "submit")
            await RunAsync(() => transfers.SubmitAsync(t.Id), $"Đã lưu và gửi duyệt phiếu {t.TransferNo}.");

        return RedirectToAction(nameof(Details), new { id = t.Id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Submit(long id)
    {
        if (await DeniedAsync(id, Side.From)) return Forbid();
        await RunAsync(() => transfers.SubmitAsync(id), "Đã gửi duyệt phiếu.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Approve(long id)
    {
        if (await DeniedAsync(id, Side.From)) return Forbid();
        await RunAsync(() => transfers.ApproveAsync(id, User.GetUserId(), User.IsInRole(Roles.Admin)),
            "Đã duyệt phiếu và giữ chỗ hàng ở kho đi.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Reject(long id, string? reason)
    {
        if (await DeniedAsync(id, Side.From)) return Forbid();
        await RunAsync(() => transfers.RejectAsync(id, reason), "Đã trả phiếu về Nháp.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Ship(long id)
    {
        if (await DeniedAsync(id, Side.From)) return Forbid();
        await RunAsync(() => transfers.ShipAsync(id, User.GetUserId()),
            "Đã xuất hàng khỏi kho đi. Phiếu chuyển sang Đang vận chuyển (chuyển vị trí trong kho thì hoàn tất ngay).");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Kho đến xác nhận số thực nhận. Form gửi các ô received[allocationId] = số lượng.</summary>
    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Receive(long id, Dictionary<long, string>? received, string? receiveNote)
    {
        if (await DeniedAsync(id, Side.To)) return Forbid();
        var parsed = new Dictionary<long, decimal>();
        foreach (var (allocationId, text) in received ?? new())
        {
            if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var qty))
            {
                TempData["Error"] = "Số thực nhận không hợp lệ.";
                return RedirectToAction(nameof(Details), new { id });
            }
            parsed[allocationId] = qty;
        }

        await RunAsync(() => transfers.ReceiveAsync(id, parsed, receiveNote, User.GetUserId()),
            "Đã xác nhận nhận hàng: tồn kho đến đã được cộng.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Cancel(long id)
    {
        if (await DeniedAsync(id, Side.From)) return Forbid();
        await RunAsync(() => transfers.CancelAsync(id), "Đã hủy phiếu.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Delete(long id)
    {
        if (await DeniedAsync(id, Side.From)) return Forbid();
        if (await RunAsync(() => transfers.DeleteAsync(id), "Đã xóa phiếu nháp."))
            return RedirectToAction(nameof(Index));
        return RedirectToAction(nameof(Details), new { id });
    }

    // ------------------------------------------------------------------

    private enum Side { Any, From, To }

    /// <summary>
    /// Quyền theo kho: xem phiếu khi được giao kho đi hoặc kho đến; lập, duyệt, xuất hàng cần kho đi;
    /// xác nhận nhận hàng cần kho đến.
    /// </summary>
    private async Task<bool> DeniedAsync(long id, Side side)
    {
        var t = await db.StockTransfers.Where(d => d.Id == id).Select(d => new { d.FromWarehouseId, d.ToWarehouseId }).FirstOrDefaultAsync();
        if (t == null) return false;
        return side switch
        {
            Side.From => !await access.CanAsync(t.FromWarehouseId),
            Side.To => !await access.CanAsync(t.ToWarehouseId),
            _ => !await access.CanAnyAsync(t.FromWarehouseId, t.ToWarehouseId)
        };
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

    private async Task<Func<int, int?, (int? UnitId, decimal Rate)?>> ValidateAsync(TransferFormVm vm)
    {
        var units = await lookups.UnitResolverAsync(vm.Lines.Select(l => l.ProductId));
        if (vm.Lines.Count == 0)
            ModelState.AddModelError("", "Phiếu phải có ít nhất một dòng hàng.");

        var internalMove = vm.FromWarehouseId == vm.ToWarehouseId;

        var productIds = vm.Lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var fromLocations = await db.Locations.Where(l => l.WarehouseId == vm.FromWarehouseId).Select(l => l.Id).ToListAsync();
        var toLocations = await db.Locations.Where(l => l.WarehouseId == vm.ToWarehouseId).Select(l => l.Id).ToListAsync();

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
            if (l.FromLocationId != null && !fromLocations.Contains(l.FromLocationId.Value))
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): vị trí lấy hàng không thuộc kho đi.");
            if (l.ToLocationId != null && !toLocations.Contains(l.ToLocationId.Value))
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): vị trí cất hàng không thuộc kho đến.");
            if (internalMove)
            {
                if (l.ToLocationId == null)
                    ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): chuyển trong cùng kho phải chọn vị trí đến.");
                else if (l.FromLocationId == l.ToLocationId)
                    ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): vị trí đến phải khác vị trí đi.");
            }
        }

        foreach (var g in vm.Lines.Where(l => products.ContainsKey(l.ProductId)).GroupBy(l => l.ProductId))
        {
            var available = await stock.GetAvailableAsync(vm.FromWarehouseId, g.Key);
            var need = g.Sum(l => l.Qty * (units(l.ProductId, l.UnitId)?.Rate ?? 1));
            if (need > available)
            {
                var p = products[g.Key];
                ModelState.AddModelError("", $"{p.Sku} - {p.Name}: cần {Fmt.Num(need)} nhưng tồn khả dụng ở kho đi chỉ còn {Fmt.Num(available)}.");
            }
        }
        return units;
    }

    private static void MapHeader(TransferFormVm vm, StockTransfer t)
    {
        t.TransferDate = vm.TransferDate.Date;
        t.FromWarehouseId = vm.FromWarehouseId;
        t.ToWarehouseId = vm.ToWarehouseId;
        t.Note = vm.Note?.Trim();
    }

    private static List<StockTransferLine> MapLines(TransferFormVm vm, Func<int, int?, (int? UnitId, decimal Rate)?> units) =>
        vm.Lines.Select(l => new StockTransferLine
        {
            ProductId = l.ProductId,
            UnitId = units(l.ProductId, l.UnitId)!.Value.UnitId,
            ConversionRate = units(l.ProductId, l.UnitId)!.Value.Rate,
            FromLocationId = l.FromLocationId,
            ToLocationId = l.ToLocationId,
            Qty = l.Qty
        }).ToList();

    private async Task LoadLookupsAsync()
    {
        ViewBag.Warehouses = await lookups.WarehousesAsync();
        ViewBag.AllWarehouses = await lookups.WarehousesAsync(all: true);
        ViewBag.Products = await lookups.ProductOptionsAsync();
        ViewBag.ProductUnits = await lookups.ProductUnitsAsync();
        ViewBag.Locations = await lookups.LocationOptionsAsync();
    }
}
