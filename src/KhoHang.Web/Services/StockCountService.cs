using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Services;

/// <summary>
/// Kiểm kê: mở đợt (chốt số sổ sách, tạm khóa ghi sổ trong phạm vi) → đếm → gửi duyệt
/// → duyệt (sinh phiếu điều chỉnh, ghi sổ chênh lệch, mở khóa).
/// </summary>
public class StockCountService(AppDbContext db, StockService stock, DocumentNumberService numbers)
{
    /// <summary>Tỷ lệ lệch (so với số sổ sách) từ mức này trở lên được coi là lệch lớn, nên đếm lại.</summary>
    public const decimal LargeDiffRatio = 0.05m;

    public static bool IsLargeDiff(StockCountLine l) =>
        l.DiffQty is { } d && d != 0 && (l.SystemQty == 0 || Math.Abs(d) / l.SystemQty >= LargeDiffRatio);

    /// <summary>Mở đợt kiểm kê và chốt số tồn sổ sách của mọi dòng tồn trong phạm vi.</summary>
    public async Task<StockCount> OpenAsync(DateTime date, int warehouseId, int? locationId, int? categoryId, string? note, int userId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        if (locationId != null && !await db.Locations.AnyAsync(l => l.Id == locationId && l.WarehouseId == warehouseId))
            throw new BusinessException("Vị trí không thuộc kho đã chọn.");

        // Không cho hai đợt đang mở chồng phạm vi trong cùng một kho
        var open = await db.StockCounts
            .Where(c => c.WarehouseId == warehouseId && (c.Status == CountStatus.Counting || c.Status == CountStatus.Pending))
            .ToListAsync();
        foreach (var c in open)
        {
            var locOverlap = c.LocationId == null || locationId == null || c.LocationId == locationId;
            var catOverlap = c.CategoryId == null || categoryId == null || c.CategoryId == categoryId;
            if (locOverlap && catOverlap)
                throw new BusinessException($"Đợt kiểm kê {c.CountNo} đang mở có phạm vi trùng. Hãy hoàn tất hoặc hủy đợt đó trước.");
        }

        // Khóa tồn của kho trong phạm vi để số chốt không bị thay đổi giữa chừng
        var rows = await db.Inventory
            .FromSqlInterpolated($"SELECT * FROM dbo.Inventory WITH (UPDLOCK, HOLDLOCK) WHERE WarehouseId = {warehouseId}")
            .Include(i => i.Product)
            .Where(i => i.QtyOnHand > 0)
            .Where(i => locationId == null || i.LocationId == locationId)
            .Where(i => categoryId == null || i.Product!.CategoryId == categoryId)
            .ToListAsync();

        var count = new StockCount
        {
            CountNo = await numbers.NextAsync("KK", date),
            CountDate = date.Date,
            WarehouseId = warehouseId,
            LocationId = locationId,
            CategoryId = categoryId,
            Note = note?.Trim(),
            Status = CountStatus.Counting,
            CreatedById = userId,
            Lines = rows
                .OrderBy(r => r.LocationId).ThenBy(r => r.Product!.Sku).ThenBy(r => r.LotId)
                .Select(r => new StockCountLine
                {
                    ProductId = r.ProductId,
                    LocationId = r.LocationId,
                    LotId = r.LotId,
                    SystemQty = r.QtyOnHand
                }).ToList()
        };
        db.StockCounts.Add(count);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return count;
    }

    /// <summary>Lưu số đếm (cho phép đếm lại nhiều lần khi đợt đang ở trạng thái Đang đếm).</summary>
    public async Task SaveCountsAsync(long id, IDictionary<long, decimal?> counted)
    {
        var count = await db.StockCounts.Include(c => c.Lines).FirstOrDefaultAsync(c => c.Id == id)
                    ?? throw new BusinessException("Không tìm thấy đợt kiểm kê.");
        if (count.Status != CountStatus.Counting)
            throw new BusinessException("Chỉ nhập số đếm được khi đợt kiểm kê đang ở trạng thái Đang đếm.");

        foreach (var line in count.Lines)
        {
            if (!counted.TryGetValue(line.Id, out var qty)) continue;
            if (qty < 0)
                throw new BusinessException("Số đếm không được âm.");
            if (qty == line.CountedQty) continue;
            line.CountedQty = qty;
            if (qty != null) line.CountTimes++;
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Thêm dòng hàng tìm thấy khi đếm nhưng không có trong sổ sách.</summary>
    public async Task AddLineAsync(long id, int productId, int? locationId, string? lotNo, DateTime? expDate, decimal countedQty)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var count = await db.StockCounts.Include(c => c.Lines).FirstOrDefaultAsync(c => c.Id == id)
                    ?? throw new BusinessException("Không tìm thấy đợt kiểm kê.");
        if (count.Status != CountStatus.Counting)
            throw new BusinessException("Chỉ thêm dòng được khi đợt kiểm kê đang ở trạng thái Đang đếm.");

        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId)
                      ?? throw new BusinessException("Mặt hàng không tồn tại.");
        if (countedQty < 0)
            throw new BusinessException("Số đếm không được âm.");
        if (count.CategoryId != null && product.CategoryId != count.CategoryId)
            throw new BusinessException($"{product.Sku} không thuộc nhóm hàng của đợt kiểm kê này.");

        if (count.LocationId != null)
            locationId = count.LocationId;
        else if (locationId != null && !await db.Locations.AnyAsync(l => l.Id == locationId && l.WarehouseId == count.WarehouseId))
            throw new BusinessException("Vị trí không thuộc kho đang kiểm kê.");

        int? lotId = null;
        if (!string.IsNullOrWhiteSpace(lotNo))
            lotId = (await stock.GetOrCreateLotAsync(productId, lotNo.Trim(), expDate)).Id;
        else if (product.TrackLot)
            throw new BusinessException($"Mặt hàng {product.Sku} quản lý theo lô: vui lòng nhập số lô.");

        if (count.Lines.Any(l => l.ProductId == productId && l.LocationId == locationId && l.LotId == lotId))
            throw new BusinessException("Dòng hàng (mặt hàng – vị trí – lô) này đã có trong đợt kiểm kê; hãy nhập số đếm vào dòng đó.");

        count.Lines.Add(new StockCountLine
        {
            ProductId = productId,
            LocationId = locationId,
            LotId = lotId,
            SystemQty = 0,
            CountedQty = countedQty,
            CountTimes = 1,
            IsAdded = true
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task RemoveAddedLineAsync(long id, long lineId)
    {
        var line = await db.StockCountLines.Include(l => l.Count).FirstOrDefaultAsync(l => l.Id == lineId && l.CountId == id)
                   ?? throw new BusinessException("Không tìm thấy dòng kiểm kê.");
        if (line.Count!.Status != CountStatus.Counting)
            throw new BusinessException("Chỉ xóa dòng được khi đợt kiểm kê đang ở trạng thái Đang đếm.");
        if (!line.IsAdded)
            throw new BusinessException("Chỉ xóa được dòng thêm trong lúc đếm; dòng sổ sách hãy nhập số đếm 0 nếu không còn hàng.");
        db.StockCountLines.Remove(line);
        await db.SaveChangesAsync();
    }

    public async Task SubmitAsync(long id, int userId)
    {
        var count = await db.StockCounts.Include(c => c.Lines).FirstOrDefaultAsync(c => c.Id == id)
                    ?? throw new BusinessException("Không tìm thấy đợt kiểm kê.");
        if (count.Status != CountStatus.Counting)
            throw new BusinessException("Chỉ gửi duyệt được đợt kiểm kê đang ở trạng thái Đang đếm.");
        var uncounted = count.Lines.Count(l => l.CountedQty == null);
        if (uncounted > 0)
            throw new BusinessException($"Còn {uncounted} dòng chưa nhập số đếm. Dòng không còn hàng hãy nhập 0.");

        count.Status = CountStatus.Pending;
        count.SubmittedById = userId;
        count.SubmittedAt = DateTime.UtcNow;
        count.RejectReason = null;
        await db.SaveChangesAsync();
    }

    /// <summary>Trả về Đang đếm để đếm lại (thường dùng cho các dòng lệch lớn).</summary>
    public async Task RejectAsync(long id, string? reason)
    {
        var count = await db.StockCounts.FirstOrDefaultAsync(c => c.Id == id)
                    ?? throw new BusinessException("Không tìm thấy đợt kiểm kê.");
        if (count.Status != CountStatus.Pending)
            throw new BusinessException("Chỉ trả về được đợt kiểm kê đang Chờ duyệt.");

        count.Status = CountStatus.Counting;
        count.RejectReason = string.IsNullOrWhiteSpace(reason) ? "Đếm lại các dòng lệch" : reason.Trim();
        await db.SaveChangesAsync();
    }

    public async Task CancelAsync(long id)
    {
        var count = await db.StockCounts.FirstOrDefaultAsync(c => c.Id == id)
                    ?? throw new BusinessException("Không tìm thấy đợt kiểm kê.");
        if (!count.IsOpen)
            throw new BusinessException("Đợt kiểm kê đã hoàn tất hoặc đã hủy.");

        count.Status = CountStatus.Cancelled;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Duyệt đợt kiểm kê: sinh phiếu điều chỉnh cho các dòng lệch, ghi sổ ngay (cập nhật tồn + sổ cái)
    /// rồi đóng đợt, mở khóa nhập/xuất. Giá trị điều chỉnh tính theo giá vốn bình quân hiện tại.
    /// </summary>
    public async Task<StockAdjustment?> ApproveAsync(long id, int userId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var count = await db.StockCounts
            .FromSqlInterpolated($"SELECT * FROM dbo.StockCounts WITH (UPDLOCK, ROWLOCK) WHERE Id = {id}")
            .SingleOrDefaultAsync()
            ?? throw new BusinessException("Không tìm thấy đợt kiểm kê.");
        if (count.Status != CountStatus.Pending)
            throw new BusinessException("Chỉ duyệt được đợt kiểm kê đang Chờ duyệt.");

        await stock.EnsurePeriodOpenAsync(count.CountDate);

        var lines = await db.StockCountLines.Where(l => l.CountId == id).OrderBy(l => l.Id).ToListAsync();
        var diffLines = lines.Where(l => l.DiffQty is { } d && d != 0).ToList();

        StockAdjustment? adj = null;
        if (diffLines.Count > 0)
        {
            var stockRows = await stock.LockStockAsync(diffLines.Select(l => l.ProductId));
            var productIds = stockRows.Keys.ToList();
            var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

            adj = new StockAdjustment
            {
                AdjustmentNo = await numbers.NextAsync("DC", count.CountDate),
                AdjustmentDate = count.CountDate,
                WarehouseId = count.WarehouseId,
                StockCountId = count.Id,
                Status = DocStatus.Posted,
                Note = $"Điều chỉnh theo kiểm kê {count.CountNo}",
                CreatedById = userId,
                PostedAt = DateTime.UtcNow
            };

            foreach (var l in diffLines)
            {
                var product = products[l.ProductId];
                var diff = l.DiffQty!.Value;

                var rows = stockRows[l.ProductId];
                var row = rows.FirstOrDefault(r => r.WarehouseId == count.WarehouseId && r.LocationId == l.LocationId && r.LotId == l.LotId);
                if (row == null)
                {
                    row = new InventoryItem
                    {
                        WarehouseId = count.WarehouseId,
                        LocationId = l.LocationId,
                        ProductId = l.ProductId,
                        LotId = l.LotId
                    };
                    db.Inventory.Add(row);
                    rows.Add(row);
                }

                if (row.QtyOnHand + diff < row.QtyReserved)
                    throw new BusinessException(
                        $"{product.Sku}: sau điều chỉnh tồn còn {Fmt.Num(row.QtyOnHand + diff)}, thấp hơn số đang giữ chỗ cho phiếu xuất/chuyển ({Fmt.Num(row.QtyReserved)}). " +
                        "Hãy hủy hoặc sửa các phiếu đó trước khi duyệt kiểm kê.");

                row.QtyOnHand += diff;
                row.UpdatedAt = DateTime.UtcNow;

                adj.Lines.Add(new StockAdjustmentLine
                {
                    ProductId = l.ProductId,
                    LocationId = l.LocationId,
                    LotId = l.LotId,
                    QtyChange = diff,
                    UnitCost = product.AvgCost
                });
            }

            db.StockAdjustments.Add(adj);
            await db.SaveChangesAsync(); // lấy Id phiếu và dòng để ghi sổ cái

            foreach (var al in adj.Lines)
            {
                db.InventoryTransactions.Add(new InventoryTransaction
                {
                    TransDate = adj.AdjustmentDate,
                    WarehouseId = adj.WarehouseId,
                    LocationId = al.LocationId,
                    ProductId = al.ProductId,
                    LotId = al.LotId,
                    TransType = TransType.Adjustment,
                    RefType = "ADJ",
                    RefId = adj.Id,
                    RefLineId = al.Id,
                    RefNo = adj.AdjustmentNo,
                    QtyChange = al.QtyChange,
                    UnitCost = al.UnitCost,
                    CreatedById = userId
                });
            }
            count.AdjustmentId = adj.Id;
        }

        count.Status = CountStatus.Completed;
        count.ApprovedById = userId;
        count.ApprovedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return adj;
    }
}
