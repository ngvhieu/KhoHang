using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using KhoHang.Web.Services;
using KhoHang.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class GoodsReceiptsController(
    AppDbContext db, StockService stock, DocumentNumberService numbers, LookupService lookups) : Controller
{
    public async Task<IActionResult> Index(string? q, DocStatus? status, int? warehouseId, DateTime? from, DateTime? to, int page = 1)
    {
        var query = db.GoodsReceipts.Include(r => r.Warehouse).Include(r => r.Supplier).Include(r => r.CreatedByUser).AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = q.Trim();
            query = query.Where(r => r.ReceiptNo.Contains(k) || (r.Supplier != null && r.Supplier.Name.Contains(k)) || (r.Note != null && r.Note.Contains(k)));
        }
        if (status != null) query = query.Where(r => r.Status == status);
        if (warehouseId != null) query = query.Where(r => r.WarehouseId == warehouseId);
        if (from != null) query = query.Where(r => r.ReceiptDate >= from.Value.Date);
        if (to != null) query = query.Where(r => r.ReceiptDate <= to.Value.Date);

        var paged = await query.OrderByDescending(r => r.ReceiptDate).ThenByDescending(r => r.Id).ToPagedListAsync(page);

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
        var r = await db.GoodsReceipts
            .Include(x => x.Warehouse)
            .Include(x => x.Supplier)
            .Include(x => x.CreatedByUser)
            .Include(x => x.ApprovedByUser)
            .Include(x => x.Lines.OrderBy(l => l.Id)).ThenInclude(l => l.Product).ThenInclude(p => p!.Unit)
            .Include(x => x.Lines).ThenInclude(l => l.Location)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);
        return r == null ? NotFound() : View(r);
    }

    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Create()
    {
        var vm = new ReceiptFormVm();
        var firstWarehouse = await db.Warehouses.Where(w => w.IsActive).OrderBy(w => w.Code).Select(w => w.Id).FirstOrDefaultAsync();
        vm.WarehouseId = firstWarehouse;
        await LoadLookupsAsync();
        return View("Edit", vm);
    }

    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Edit(long id)
    {
        var r = await db.GoodsReceipts.Include(x => x.Lines.OrderBy(l => l.Id)).FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        if (r.Status != DocStatus.Draft)
        {
            TempData["Error"] = "Chỉ sửa được phiếu ở trạng thái Nháp.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var vm = new ReceiptFormVm
        {
            Id = r.Id,
            ReceiptNo = r.ReceiptNo,
            RejectReason = r.RejectReason,
            ReceiptDate = r.ReceiptDate,
            WarehouseId = r.WarehouseId,
            ReceiptType = r.ReceiptType,
            SupplierId = r.SupplierId,
            Note = r.Note,
            Lines = r.Lines.Select(l => new ReceiptLineVm
            {
                ProductId = l.ProductId,
                LocationId = l.LocationId,
                LotNo = l.LotNo,
                ExpDate = l.ExpDate,
                Qty = l.Qty,
                UnitCost = l.UnitCost
            }).ToList()
        };
        await LoadLookupsAsync();
        return View(vm);
    }

    /// <param name="command">"save" = lưu nháp, "submit" = lưu và gửi duyệt.</param>
    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Save(ReceiptFormVm vm, string? command)
    {
        // Bỏ dòng trống và tự kiểm tra lại các dòng (lỗi bind của dòng trống không còn ý nghĩa)
        foreach (var key in ModelState.Keys.Where(k => k.StartsWith("Lines", StringComparison.Ordinal)).ToList())
            ModelState.Remove(key);
        vm.Lines = vm.Lines.Where(l => l.ProductId > 0).ToList();
        await ValidateAsync(vm);

        if (!ModelState.IsValid)
        {
            await LoadLookupsAsync();
            return View("Edit", vm);
        }

        GoodsReceipt r;
        if (vm.Id == 0)
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            r = new GoodsReceipt
            {
                ReceiptNo = await numbers.NextAsync("PN", vm.ReceiptDate),
                Status = DocStatus.Draft,
                CreatedById = User.GetUserId()
            };
            MapHeader(vm, r);
            r.Lines = MapLines(vm);
            db.GoodsReceipts.Add(r);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        else
        {
            var existing = await db.GoodsReceipts.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == vm.Id);
            if (existing == null) return NotFound();
            if (existing.Status != DocStatus.Draft)
            {
                TempData["Error"] = "Phiếu không còn ở trạng thái Nháp nên không sửa được.";
                return RedirectToAction(nameof(Details), new { id = vm.Id });
            }

            r = existing;
            MapHeader(vm, r);
            db.GoodsReceiptLines.RemoveRange(r.Lines);
            foreach (var line in MapLines(vm))
            {
                line.ReceiptId = r.Id;
                db.GoodsReceiptLines.Add(line);
            }
            await db.SaveChangesAsync();
        }

        TempData["Success"] = $"Đã lưu phiếu {r.ReceiptNo}.";
        if (command == "submit")
            await RunAsync(() => stock.SubmitReceiptAsync(r.Id), $"Đã lưu và gửi duyệt phiếu {r.ReceiptNo}.");

        return RedirectToAction(nameof(Details), new { id = r.Id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Submit(long id)
    {
        await RunAsync(() => stock.SubmitReceiptAsync(id), "Đã gửi duyệt phiếu.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Approve(long id)
    {
        await RunAsync(() => stock.ApproveReceiptAsync(id, User.GetUserId(), User.IsInRole(Roles.Admin)), "Đã duyệt phiếu.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Reject(long id, string? reason)
    {
        await RunAsync(() => stock.RejectReceiptAsync(id, reason), "Đã trả phiếu về Nháp.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Post(long id)
    {
        await RunAsync(() => stock.PostReceiptAsync(id, User.GetUserId()), "Đã ghi sổ: tồn kho đã được cộng.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Approvers)]
    public async Task<IActionResult> Cancel(long id)
    {
        await RunAsync(() => stock.CancelReceiptAsync(id), "Đã hủy phiếu.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.DocEditors)]
    public async Task<IActionResult> Delete(long id)
    {
        if (await RunAsync(() => stock.DeleteReceiptAsync(id), "Đã xóa phiếu nháp."))
            return RedirectToAction(nameof(Index));
        return RedirectToAction(nameof(Details), new { id });
    }

    // ------------------------------------------------------------------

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

    private async Task ValidateAsync(ReceiptFormVm vm)
    {
        if (vm.Lines.Count == 0)
            ModelState.AddModelError("", "Phiếu phải có ít nhất một dòng hàng.");
        if (vm.ReceiptType == ReceiptType.Purchase && vm.SupplierId == null)
            ModelState.AddModelError(nameof(vm.SupplierId), "Phiếu nhập mua hàng phải chọn nhà cung cấp.");

        var productIds = vm.Lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var locationIds = await db.Locations.Where(l => l.WarehouseId == vm.WarehouseId).Select(l => l.Id).ToListAsync();

        for (var i = 0; i < vm.Lines.Count; i++)
        {
            var l = vm.Lines[i];
            var n = i + 1;
            l.LotNo = string.IsNullOrWhiteSpace(l.LotNo) ? null : l.LotNo.Trim();

            if (!products.TryGetValue(l.ProductId, out var p))
            {
                ModelState.AddModelError("", $"Dòng {n}: mặt hàng không tồn tại.");
                continue;
            }
            if (l.Qty <= 0)
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): số lượng phải lớn hơn 0.");
            if (l.UnitCost < 0)
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): đơn giá không được âm.");
            if (l.LocationId != null && !locationIds.Contains(l.LocationId.Value))
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): vị trí không thuộc kho đã chọn.");
            if (p.TrackLot && l.LotNo == null)
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): mặt hàng quản lý theo lô, vui lòng nhập số lô.");
            if (p.TrackExpiry && l.ExpDate == null)
                ModelState.AddModelError("", $"Dòng {n} ({p.Sku}): vui lòng nhập hạn sử dụng.");
        }
    }

    private static void MapHeader(ReceiptFormVm vm, GoodsReceipt r)
    {
        r.ReceiptDate = vm.ReceiptDate.Date;
        r.WarehouseId = vm.WarehouseId;
        r.ReceiptType = vm.ReceiptType;
        r.SupplierId = vm.SupplierId;
        r.Note = vm.Note?.Trim();
    }

    private static List<GoodsReceiptLine> MapLines(ReceiptFormVm vm) =>
        vm.Lines.Select(l => new GoodsReceiptLine
        {
            ProductId = l.ProductId,
            LocationId = l.LocationId,
            LotNo = l.LotNo,
            ExpDate = l.ExpDate?.Date,
            Qty = l.Qty,
            UnitCost = l.UnitCost
        }).ToList();

    private async Task LoadLookupsAsync()
    {
        ViewBag.Warehouses = await lookups.WarehousesAsync();
        ViewBag.Suppliers = await lookups.SuppliersAsync();
        ViewBag.Products = await lookups.ProductOptionsAsync();
        ViewBag.Locations = await lookups.LocationOptionsAsync();
    }
}
