using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Services;

public record MovementRow(
    int ProductId, string Sku, string Name, string UnitName, string? CategoryName,
    decimal OpeningQty, decimal InQty, decimal OutQty, decimal TransferQty, decimal AdjustQty, decimal ClosingQty,
    decimal OpeningValue, decimal InValue, decimal OutValue, decimal TransferValue, decimal AdjustValue, decimal ClosingValue);

public record StockValueRow(
    int ProductId, string Sku, string Name, string UnitName, string? CategoryName, string WarehouseCode,
    decimal Qty, decimal Reserved, decimal AvgCost, decimal Value);

/// <summary>Báo cáo tồn kho và khóa sổ cuối tháng.</summary>
public class ReportService(AppDbContext db)
{
    // =====================================================================
    // BÁO CÁO NHẬP – XUẤT – TỒN
    // =====================================================================

    /// <summary>
    /// Tồn đầu kỳ, nhập, xuất, chuyển kho, điều chỉnh, tồn cuối kỳ theo mặt hàng trong [from, to].
    /// Tồn đầu lấy từ số dư của tháng gần nhất đã khóa trước ngày bắt đầu, cộng phát sinh sau đó.
    /// Giá trị = tổng (số lượng × đơn giá) trên sổ cái, tức giá trị theo giá vốn bình quân.
    /// </summary>
    /// <param name="warehouseIds">Các kho cần tính; null = mọi kho.</param>
    public async Task<List<MovementRow>> StockMovementAsync(DateTime from, DateTime to, int[]? warehouseIds, int? categoryId)
    {
        from = from.Date;
        to = to.Date;

        var baseEnd = await db.ClosedPeriods.Where(p => p.PeriodEnd < from)
            .OrderByDescending(p => p.PeriodEnd).Select(p => (DateTime?)p.PeriodEnd).FirstOrDefaultAsync();

        var balances = baseEnd == null
            ? new List<(int ProductId, decimal Qty, decimal Value)>()
            : (await db.PeriodBalances
                .Where(b => b.PeriodEnd == baseEnd && (warehouseIds == null || warehouseIds.Contains(b.WarehouseId)))
                .GroupBy(b => b.ProductId)
                .Select(g => new { g.Key, Qty = g.Sum(b => b.Qty), Value = g.Sum(b => b.Value) })
                .ToListAsync())
              .Select(x => (ProductId: x.Key, x.Qty, x.Value)).ToList();

        var afterBase = baseEnd?.AddDays(1) ?? DateTime.MinValue;
        var trans = await db.InventoryTransactions
            .Where(t => t.TransDate >= afterBase && t.TransDate <= to && (warehouseIds == null || warehouseIds.Contains(t.WarehouseId)))
            .GroupBy(t => new { t.ProductId, Before = t.TransDate < from, t.TransType, In = t.QtyChange > 0 })
            .Select(g => new
            {
                g.Key.ProductId, g.Key.Before, g.Key.TransType, g.Key.In,
                Qty = g.Sum(t => t.QtyChange),
                Value = g.Sum(t => t.QtyChange * t.UnitCost)
            })
            .ToListAsync();

        var productIds = balances.Select(b => b.ProductId).Concat(trans.Select(t => t.ProductId)).Distinct().ToList();
        var products = await db.Products
            .Where(p => productIds.Contains(p.Id) && (categoryId == null || p.CategoryId == categoryId))
            .Select(p => new { p.Id, p.Sku, p.Name, UnitName = p.Unit!.Name, CategoryName = p.Category == null ? null : p.Category.Name })
            .ToListAsync();

        var rows = new List<MovementRow>();
        foreach (var p in products.OrderBy(p => p.Sku))
        {
            var bal = balances.FirstOrDefault(b => b.ProductId == p.Id);
            var mine = trans.Where(t => t.ProductId == p.Id).ToList();
            var before = mine.Where(t => t.Before).ToList();
            var period = mine.Where(t => !t.Before).ToList();

            var openQty = bal.Qty + before.Sum(t => t.Qty);
            var openVal = bal.Value + before.Sum(t => t.Value);
            var inQty = period.Where(t => t.TransType == TransType.Receipt).Sum(t => t.Qty);
            var inVal = period.Where(t => t.TransType == TransType.Receipt).Sum(t => t.Value);
            var outQty = -period.Where(t => t.TransType == TransType.Issue).Sum(t => t.Qty);
            var outVal = -period.Where(t => t.TransType == TransType.Issue).Sum(t => t.Value);
            var trQty = period.Where(t => t.TransType is TransType.TransferIn or TransType.TransferOut).Sum(t => t.Qty);
            var trVal = period.Where(t => t.TransType is TransType.TransferIn or TransType.TransferOut).Sum(t => t.Value);
            var adjQty = period.Where(t => t.TransType == TransType.Adjustment).Sum(t => t.Qty);
            var adjVal = period.Where(t => t.TransType == TransType.Adjustment).Sum(t => t.Value);

            if (openQty == 0 && inQty == 0 && outQty == 0 && trQty == 0 && adjQty == 0 && period.Count == 0)
                continue;

            rows.Add(new MovementRow(p.Id, p.Sku, p.Name, p.UnitName, p.CategoryName,
                openQty, inQty, outQty, trQty, adjQty, openQty + inQty - outQty + trQty + adjQty,
                Math.Round(openVal, 0), Math.Round(inVal, 0), Math.Round(outVal, 0), Math.Round(trVal, 0), Math.Round(adjVal, 0),
                Math.Round(openVal + inVal - outVal + trVal + adjVal, 0)));
        }
        return rows;
    }

    // =====================================================================
    // GIÁ TRỊ TỒN HIỆN TẠI
    // =====================================================================

    public async Task<List<StockValueRow>> StockValueAsync(int[]? warehouseIds, int? categoryId)
    {
        var data = await db.Inventory
            .Where(i => i.QtyOnHand != 0 && (warehouseIds == null || warehouseIds.Contains(i.WarehouseId)))
            .Where(i => categoryId == null || i.Product!.CategoryId == categoryId)
            .GroupBy(i => new { i.ProductId, i.WarehouseId })
            .Select(g => new { g.Key.ProductId, g.Key.WarehouseId, Qty = g.Sum(i => i.QtyOnHand), Reserved = g.Sum(i => i.QtyReserved) })
            .ToListAsync();

        var pids = data.Select(d => d.ProductId).Distinct().ToList();
        var products = await db.Products.Where(p => pids.Contains(p.Id))
            .Select(p => new { p.Id, p.Sku, p.Name, p.AvgCost, UnitName = p.Unit!.Name, CategoryName = p.Category == null ? null : p.Category.Name })
            .ToDictionaryAsync(p => p.Id);
        var warehouses = await db.Warehouses.ToDictionaryAsync(w => w.Id, w => w.Code);

        return data
            .Select(d =>
            {
                var p = products[d.ProductId];
                return new StockValueRow(d.ProductId, p.Sku, p.Name, p.UnitName, p.CategoryName, warehouses[d.WarehouseId],
                    d.Qty, d.Reserved, p.AvgCost, Math.Round(d.Qty * p.AvgCost, 0));
            })
            .OrderBy(r => r.CategoryName ?? "~").ThenBy(r => r.Sku).ThenBy(r => r.WarehouseCode)
            .ToList();
    }

    // =====================================================================
    // KHÓA SỔ CUỐI THÁNG
    // =====================================================================

    /// <summary>Ngày cuối của tháng khóa sổ gần nhất (null nếu chưa khóa tháng nào).</summary>
    public Task<DateTime?> LastClosedEndAsync() =>
        db.ClosedPeriods.OrderByDescending(p => p.PeriodEnd).Select(p => (DateTime?)p.PeriodEnd).FirstOrDefaultAsync();

    /// <summary>Các vướng mắc khiến chưa khóa được tháng: phiếu chưa ghi sổ, đợt kiểm kê đang mở.</summary>
    public async Task<List<string>> CloseBlockersAsync(DateTime periodEnd)
    {
        var issues = new List<string>();
        var open = new[] { DocStatus.Pending, DocStatus.Approved };

        var gr = await db.GoodsReceipts.Where(x => x.ReceiptDate <= periodEnd && open.Contains(x.Status)).Select(x => x.ReceiptNo).ToListAsync();
        var gi = await db.GoodsIssues.Where(x => x.IssueDate <= periodEnd && open.Contains(x.Status)).Select(x => x.IssueNo).ToListAsync();
        var tr = await db.StockTransfers.Where(x => x.TransferDate <= periodEnd && (open.Contains(x.Status) || x.Status == DocStatus.InTransit))
            .Select(x => x.TransferNo).ToListAsync();
        var kk = await db.StockCounts.Where(x => x.CountDate <= periodEnd && (x.Status == CountStatus.Counting || x.Status == CountStatus.Pending))
            .Select(x => x.CountNo).ToListAsync();

        void Add(string label, List<string> nos)
        {
            if (nos.Count > 0)
                issues.Add($"{nos.Count} {label} chưa hoàn tất: {string.Join(", ", nos.Take(5))}{(nos.Count > 5 ? ", …" : "")}");
        }
        Add("phiếu nhập", gr);
        Add("phiếu xuất", gi);
        Add("phiếu chuyển kho", tr);
        Add("đợt kiểm kê", kk);
        return issues;
    }

    /// <summary>
    /// Khóa sổ một tháng: chốt số dư kho – mặt hàng tại ngày cuối tháng.
    /// Phải khóa lần lượt từng tháng sau tháng khóa gần nhất, và chỉ khóa tháng đã kết thúc.
    /// </summary>
    public async Task<ClosedPeriod> CloseAsync(DateTime month, int userId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var start = new DateTime(month.Year, month.Month, 1);
        var end = start.AddMonths(1).AddDays(-1);
        if (end >= DateTime.Today)
            throw new BusinessException($"Tháng {start:MM/yyyy} chưa kết thúc nên chưa khóa sổ được.");

        var lastEnd = await db.ClosedPeriods
            .FromSqlRaw("SELECT * FROM dbo.ClosedPeriods WITH (UPDLOCK, HOLDLOCK)")
            .OrderByDescending(p => p.PeriodEnd).Select(p => (DateTime?)p.PeriodEnd).FirstOrDefaultAsync();
        if (lastEnd != null && start != lastEnd.Value.AddDays(1))
            throw new BusinessException(lastEnd >= end
                ? $"Tháng {start:MM/yyyy} đã được khóa sổ."
                : $"Phải khóa sổ lần lượt: tháng tiếp theo cần khóa là {lastEnd.Value.AddDays(1):MM/yyyy}.");

        var blockers = await CloseBlockersAsync(end);
        if (blockers.Count > 0)
            throw new BusinessException("Chưa khóa sổ được vì còn " + string.Join("; ", blockers) + ".");

        // Số dư = số dư tháng trước + phát sinh trong tháng
        var prev = lastEnd == null
            ? new Dictionary<(int, int), (decimal Qty, decimal Value)>()
            : await db.PeriodBalances.Where(b => b.PeriodEnd == lastEnd)
                .ToDictionaryAsync(b => (b.WarehouseId, b.ProductId), b => (b.Qty, b.Value));
        var fromDate = lastEnd?.AddDays(1) ?? DateTime.MinValue;
        var moves = await db.InventoryTransactions
            .Where(t => t.TransDate >= fromDate && t.TransDate <= end)
            .GroupBy(t => new { t.WarehouseId, t.ProductId })
            .Select(g => new { g.Key.WarehouseId, g.Key.ProductId, Qty = g.Sum(t => t.QtyChange), Value = g.Sum(t => t.QtyChange * t.UnitCost) })
            .ToListAsync();

        var result = new Dictionary<(int, int), (decimal Qty, decimal Value)>(prev);
        foreach (var m in moves)
        {
            var key = (m.WarehouseId, m.ProductId);
            var cur = result.GetValueOrDefault(key);
            result[key] = (cur.Qty + m.Qty, cur.Value + m.Value);
        }

        foreach (var ((wh, pid), v) in result.Where(r => r.Value.Qty != 0 || r.Value.Value != 0))
        {
            db.PeriodBalances.Add(new PeriodBalance
            {
                PeriodEnd = end, WarehouseId = wh, ProductId = pid, Qty = v.Qty, Value = Math.Round(v.Value, 2)
            });
        }

        var period = new ClosedPeriod { PeriodStart = start, PeriodEnd = end, ClosedById = userId };
        db.ClosedPeriods.Add(period);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return period;
    }

    /// <summary>Mở lại tháng khóa gần nhất (xóa số dư đã chốt của tháng đó).</summary>
    public async Task ReopenLatestAsync()
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var last = await db.ClosedPeriods.OrderByDescending(p => p.PeriodEnd).FirstOrDefaultAsync()
                   ?? throw new BusinessException("Chưa có tháng nào được khóa sổ.");
        await db.PeriodBalances.Where(b => b.PeriodEnd == last.PeriodEnd).ExecuteDeleteAsync();
        db.ClosedPeriods.Remove(last);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
