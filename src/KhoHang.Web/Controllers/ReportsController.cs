using ClosedXML.Excel;
using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class ReportsController(AppDbContext db, ReportService reports, LookupService lookups, WarehouseAccess access) : Controller
{
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // ------------------------------------------------------------------
    // Nhập – xuất – tồn
    // ------------------------------------------------------------------

    public async Task<IActionResult> StockMovement(DateTime? from, DateTime? to, int? warehouseId, int? categoryId)
    {
        var (f, t) = Range(from, to);
        if (await ScopeAsync(warehouseId) is not { } sc) return Forbid();
        ViewBag.Rows = await reports.StockMovementAsync(f, t, sc.Ids, categoryId);
        await LoadFiltersAsync(f, t, warehouseId, categoryId);
        return View();
    }

    public async Task<IActionResult> StockMovementExcel(DateTime? from, DateTime? to, int? warehouseId, int? categoryId)
    {
        var (f, t) = Range(from, to);
        if (await ScopeAsync(warehouseId) is not { } sc) return Forbid();
        var rows = await reports.StockMovementAsync(f, t, sc.Ids, categoryId);
        var withValue = User.IsInAnyRole(Roles.CostViewers);

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Nhap xuat ton");
        var title = $"BÁO CÁO NHẬP – XUẤT – TỒN từ {Fmt.Date(f)} đến {Fmt.Date(t)}";
        var scope = await ScopeTextAsync(warehouseId, categoryId);

        var headers = new List<string> { "Mã hàng", "Tên hàng", "ĐVT", "Nhóm hàng", "Tồn đầu", "Nhập", "Xuất", "Chuyển kho", "Điều chỉnh", "Tồn cuối" };
        if (withValue) headers.AddRange(["Giá trị đầu kỳ", "Giá trị nhập", "Giá trị xuất", "Giá trị chuyển", "Giá trị điều chỉnh", "Giá trị cuối kỳ"]);

        var r = WriteHeader(ws, title, scope, headers);
        var first = r;
        foreach (var x in rows)
        {
            var c = 1;
            ws.Cell(r, c++).Value = x.Sku;
            ws.Cell(r, c++).Value = x.Name;
            ws.Cell(r, c++).Value = x.UnitName;
            ws.Cell(r, c++).Value = x.CategoryName ?? "";
            foreach (var v in new[] { x.OpeningQty, x.InQty, x.OutQty, x.TransferQty, x.AdjustQty, x.ClosingQty })
                ws.Cell(r, c++).Value = v;
            if (withValue)
                foreach (var v in new[] { x.OpeningValue, x.InValue, x.OutValue, x.TransferValue, x.AdjustValue, x.ClosingValue })
                    ws.Cell(r, c++).Value = v;
            r++;
        }
        WriteTotals(ws, first, r, 5, headers.Count);
        ws.Range(first, 5, Math.Max(first, r), 10).Style.NumberFormat.Format = "#,##0.####";
        if (withValue) ws.Range(first, 11, Math.Max(first, r), headers.Count).Style.NumberFormat.Format = "#,##0";
        Finish(ws, headers.Count);

        return File(Save(wb), XlsxType, $"nhap-xuat-ton_{f:yyyyMMdd}-{t:yyyyMMdd}.xlsx");
    }

    // ------------------------------------------------------------------
    // Giá trị tồn hiện tại
    // ------------------------------------------------------------------

    [Authorize(Roles = Roles.CostViewers)]
    public async Task<IActionResult> StockValue(int? warehouseId, int? categoryId)
    {
        if (await ScopeAsync(warehouseId) is not { } sc) return Forbid();
        ViewBag.Rows = await reports.StockValueAsync(sc.Ids, categoryId);
        await LoadFiltersAsync(null, null, warehouseId, categoryId);
        return View();
    }

    [Authorize(Roles = Roles.CostViewers)]
    public async Task<IActionResult> StockValueExcel(int? warehouseId, int? categoryId)
    {
        if (await ScopeAsync(warehouseId) is not { } sc) return Forbid();
        var rows = await reports.StockValueAsync(sc.Ids, categoryId);
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Gia tri ton");
        var headers = new List<string> { "Mã hàng", "Tên hàng", "ĐVT", "Nhóm hàng", "Kho", "Tồn thực", "Đã giữ chỗ", "Giá vốn bình quân", "Giá trị tồn" };
        var r = WriteHeader(ws, $"GIÁ TRỊ TỒN KHO ngày {Fmt.Date(DateTime.Today)}", await ScopeTextAsync(warehouseId, categoryId), headers);
        var first = r;
        foreach (var x in rows)
        {
            ws.Cell(r, 1).Value = x.Sku;
            ws.Cell(r, 2).Value = x.Name;
            ws.Cell(r, 3).Value = x.UnitName;
            ws.Cell(r, 4).Value = x.CategoryName ?? "";
            ws.Cell(r, 5).Value = x.WarehouseCode;
            ws.Cell(r, 6).Value = x.Qty;
            ws.Cell(r, 7).Value = x.Reserved;
            ws.Cell(r, 8).Value = x.AvgCost;
            ws.Cell(r, 9).Value = x.Value;
            r++;
        }
        ws.Cell(r, 8).Value = "Tổng giá trị";
        ws.Cell(r, 9).FormulaA1 = rows.Count > 0 ? $"SUM(I{first}:I{r - 1})" : "0";
        ws.Range(r, 1, r, 9).Style.Font.Bold = true;
        ws.Range(first, 6, Math.Max(first, r), 7).Style.NumberFormat.Format = "#,##0.####";
        ws.Range(first, 8, Math.Max(first, r), 9).Style.NumberFormat.Format = "#,##0";
        Finish(ws, headers.Count);

        return File(Save(wb), XlsxType, $"gia-tri-ton_{DateTime.Today:yyyyMMdd}.xlsx");
    }

    // ------------------------------------------------------------------
    // Khóa sổ cuối tháng
    // ------------------------------------------------------------------

    public async Task<IActionResult> Periods()
    {
        var closed = await db.ClosedPeriods.Include(p => p.ClosedByUser).OrderByDescending(p => p.PeriodEnd).ToListAsync();
        var lastEnd = closed.FirstOrDefault()?.PeriodEnd;

        // Tháng cần khóa tiếp theo: tháng sau tháng khóa gần nhất, hoặc tháng có giao dịch sớm nhất
        DateTime? next = null;
        if (lastEnd != null) next = lastEnd.Value.AddDays(1);
        else
        {
            var firstTrans = await db.InventoryTransactions.OrderBy(t => t.TransDate).Select(t => (DateTime?)t.TransDate).FirstOrDefaultAsync();
            if (firstTrans != null) next = new DateTime(firstTrans.Value.Year, firstTrans.Value.Month, 1);
        }

        ViewBag.Closed = closed;
        ViewBag.Next = next;
        if (next != null)
        {
            var end = next.Value.AddMonths(1).AddDays(-1);
            ViewBag.NextEnded = end < DateTime.Today;
            ViewBag.Blockers = await reports.CloseBlockersAsync(end);
        }
        return View();
    }

    [HttpPost]
    [Authorize(Roles = Roles.PeriodClosers)]
    public async Task<IActionResult> ClosePeriod(DateTime month)
    {
        try
        {
            var p = await reports.CloseAsync(month, User.GetUserId());
            TempData["Success"] = $"Đã khóa sổ tháng {p.PeriodStart:MM/yyyy}. Chứng từ đến hết ngày {Fmt.Date(p.PeriodEnd)} không ghi sổ được nữa.";
        }
        catch (BusinessException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Periods));
    }

    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> ReopenPeriod()
    {
        try
        {
            await reports.ReopenLatestAsync();
            TempData["Success"] = "Đã mở lại tháng khóa sổ gần nhất.";
        }
        catch (BusinessException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Periods));
    }

    // ------------------------------------------------------------------

    private record Scope(int[]? Ids);

    /// <summary>Kho đưa vào báo cáo: kho đã chọn (nếu được giao) hoặc mọi kho được giao. null = không có quyền.</summary>
    private async Task<Scope?> ScopeAsync(int? warehouseId)
    {
        if (warehouseId != null)
            return await access.CanAsync(warehouseId.Value) ? new Scope([warehouseId.Value]) : null;
        return new Scope(await access.AllowedAsync());
    }

    private static (DateTime From, DateTime To) Range(DateTime? from, DateTime? to)
    {
        var t = (to ?? DateTime.Today).Date;
        var f = (from ?? new DateTime(t.Year, t.Month, 1)).Date;
        return f <= t ? (f, t) : (t, f);
    }

    private async Task LoadFiltersAsync(DateTime? from, DateTime? to, int? warehouseId, int? categoryId)
    {
        ViewBag.From = from;
        ViewBag.To = to;
        ViewBag.WarehouseId = warehouseId;
        ViewBag.CategoryId = categoryId;
        ViewBag.Warehouses = await lookups.WarehousesAsync();
        ViewBag.Categories = await lookups.CategoriesAsync();
        ViewBag.CanSeeCost = User.IsInAnyRole(Roles.CostViewers);
    }

    private async Task<string> ScopeTextAsync(int? warehouseId, int? categoryId)
    {
        var wh = warehouseId == null ? "Mọi kho" : "Kho " + await db.Warehouses.Where(w => w.Id == warehouseId).Select(w => w.Code + " - " + w.Name).FirstOrDefaultAsync();
        var cat = categoryId == null ? "mọi nhóm hàng" : "nhóm " + await db.Categories.Where(c => c.Id == categoryId).Select(c => c.Name).FirstOrDefaultAsync();
        return $"{wh}, {cat}. Lập ngày {Fmt.Date(DateTime.Today)} bởi {User.GetFullName()}.";
    }

    private static int WriteHeader(IXLWorksheet ws, string title, string scope, List<string> headers)
    {
        ws.Cell(1, 1).Value = title;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = scope;
        ws.Cell(2, 1).Style.Font.Italic = true;
        for (var i = 0; i < headers.Count; i++)
            ws.Cell(4, i + 1).Value = headers[i];
        var head = ws.Range(4, 1, 4, headers.Count);
        head.Style.Font.Bold = true;
        head.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EBE7");
        head.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
        return 5;
    }

    private static void WriteTotals(IXLWorksheet ws, int first, int row, int fromCol, int toCol)
    {
        ws.Cell(row, 1).Value = "Cộng";
        for (var c = fromCol; c <= toCol; c++)
        {
            var col = ws.Column(c).ColumnLetter();
            ws.Cell(row, c).FormulaA1 = row > first ? $"SUM({col}{first}:{col}{row - 1})" : "0";
        }
        ws.Range(row, 1, row, toCol).Style.Font.Bold = true;
        ws.Range(row, 1, row, toCol).Style.Border.TopBorder = XLBorderStyleValues.Thin;
    }

    private static void Finish(IXLWorksheet ws, int cols)
    {
        ws.SheetView.FreezeRows(4);
        ws.Columns(1, cols).AdjustToContents(4, 200);
        ws.Column(2).Width = Math.Min(ws.Column(2).Width, 45);
    }

    private static byte[] Save(XLWorkbook wb)
    {
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
