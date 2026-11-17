using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Services;

/// <summary>
/// Nghiệp vụ chuyển kho hai bước:
/// Nháp → Chờ duyệt → Đã duyệt (giữ chỗ hàng ở kho đi theo FEFO)
/// → Đang vận chuyển (ghi sổ xuất ở kho đi) → Hoàn tất (kho đến xác nhận số thực nhận, ghi sổ nhập).
/// Chuyển trong cùng một kho (đổi ô kệ) hoàn tất ngay khi xuất.
/// </summary>
public class TransferService(AppDbContext db, StockService stock)
{
    public async Task SubmitAsync(long id)
    {
        var t = await db.StockTransfers.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu chuyển kho.");
        if (t.Status != DocStatus.Draft)
            throw new BusinessException("Chỉ gửi duyệt được phiếu ở trạng thái Nháp.");
        if (t.Lines.Count == 0)
            throw new BusinessException("Phiếu chưa có dòng hàng nào.");

        t.Status = DocStatus.Pending;
        t.RejectReason = null;
        await db.SaveChangesAsync();
    }

    public async Task RejectAsync(long id, string? reason)
    {
        var t = await db.StockTransfers.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu chuyển kho.");
        if (t.Status != DocStatus.Pending)
            throw new BusinessException("Chỉ từ chối được phiếu đang Chờ duyệt.");

        t.Status = DocStatus.Draft;
        t.RejectReason = string.IsNullOrWhiteSpace(reason) ? "Không ghi lý do" : reason.Trim();
        await db.SaveChangesAsync();
    }

    public async Task DeleteAsync(long id)
    {
        var t = await db.StockTransfers.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu chuyển kho.");
        if (t.Status != DocStatus.Draft)
            throw new BusinessException("Chỉ xóa được phiếu Nháp.");

        db.StockTransfers.Remove(t);
        await db.SaveChangesAsync();
    }

    /// <summary>Duyệt phiếu và giữ chỗ hàng ở kho đi, phân bổ theo FEFO.</summary>
    public async Task ApproveAsync(long id, int userId, bool isAdmin)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var t = await LockAsync(id);
        StockService.EnsureCanApprove(t.Status, t.CreatedById, userId, isAdmin);

        var lines = await db.StockTransferLines.Where(l => l.TransferId == id).OrderBy(l => l.Id).ToListAsync();
        if (lines.Count == 0)
            throw new BusinessException("Phiếu chưa có dòng hàng nào.");

        var rows = await stock.LockStockAsync(lines.Select(l => l.ProductId));
        var productIds = rows.Keys.ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        foreach (var line in lines)
        {
            var candidates = rows[line.ProductId]
                .Where(s => s.WarehouseId == t.FromWarehouseId)
                .Where(s => line.FromLocationId == null || s.LocationId == line.FromLocationId)
                .Where(s => s.QtyOnHand - s.QtyReserved > 0)
                .OrderBy(s => s.Lot?.ExpDate ?? DateTime.MaxValue)
                .ThenBy(s => s.LotId ?? 0)
                .ThenBy(s => s.Id)
                .ToList();

            var remaining = line.BaseQty;
            foreach (var row in candidates)
            {
                var take = Math.Min(row.QtyOnHand - row.QtyReserved, remaining);
                row.QtyReserved += take;
                row.UpdatedAt = DateTime.UtcNow;
                db.StockTransferAllocations.Add(new StockTransferAllocation
                {
                    TransferLineId = line.Id,
                    InventoryId = row.Id,
                    LotId = row.LotId,
                    Qty = take
                });
                remaining -= take;
                if (remaining <= 0) break;
            }

            if (remaining > 0)
            {
                var p = products[line.ProductId];
                throw new BusinessException(
                    $"Không đủ tồn khả dụng ở kho đi cho {p.Sku} - {p.Name}: còn thiếu {Fmt.Num(remaining)}.");
            }
        }

        t.Status = DocStatus.Approved;
        t.ApprovedById = userId;
        t.ApprovedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>
    /// Kho đi xuất hàng: trừ tồn và giải phóng giữ chỗ ở kho đi, ghi sổ "Chuyển đi".
    /// Nếu chuyển trong cùng kho thì nhận đủ ngay (đổi vị trí) và hoàn tất phiếu.
    /// </summary>
    public async Task ShipAsync(long id, int userId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var t = await LockAsync(id);
        if (t.Status != DocStatus.Approved)
            throw new BusinessException("Phiếu phải ở trạng thái Đã duyệt mới xuất hàng được.");

        var (lines, allocations, rowsById, products) = await LoadForPostingAsync(id);

        await stock.EnsurePeriodOpenAsync(t.TransferDate);
        await stock.EnsureNotLockedByCountAsync(t.FromWarehouseId,
            allocations.Select(a => (rowsById[a.InventoryId].ProductId, rowsById[a.InventoryId].LocationId)));

        var lineById = lines.ToDictionary(l => l.Id);
        foreach (var a in allocations)
        {
            var row = rowsById[a.InventoryId];
            var line = lineById[a.TransferLineId];
            var product = products[line.ProductId];

            if (row.QtyOnHand < a.Qty)
                throw new BusinessException($"Tồn thực tế của {product.Sku} ở kho đi không còn đủ để xuất. Hãy kiểm tra lại tồn kho.");

            row.QtyOnHand -= a.Qty;
            row.QtyReserved = Math.Max(0, row.QtyReserved - a.Qty);
            row.UpdatedAt = DateTime.UtcNow;
            a.UnitCost = product.AvgCost;

            db.InventoryTransactions.Add(new InventoryTransaction
            {
                TransDate = t.TransferDate.Date,
                WarehouseId = row.WarehouseId,
                LocationId = row.LocationId,
                ProductId = row.ProductId,
                LotId = row.LotId,
                TransType = TransType.TransferOut,
                RefType = "TR",
                RefId = t.Id,
                RefLineId = line.Id,
                RefNo = t.TransferNo,
                QtyChange = -a.Qty,
                UnitCost = product.AvgCost,
                CreatedById = userId
            });
        }

        t.Status = DocStatus.InTransit;
        t.ShippedById = userId;
        t.ShippedAt = DateTime.UtcNow;

        if (t.IsInternalMove)
        {
            // Đổi ô kệ trong cùng kho: hàng không đi đường, nhận đủ ngay
            foreach (var a in allocations) a.ReceivedQty = a.Qty;
            ReceiveCore(t, lines, allocations, rowsById, userId, note: null);
        }

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>
    /// Kho đến xác nhận số thực nhận cho từng phần hàng (lô): cộng tồn kho đến, ghi sổ "Chuyển đến".
    /// Phần thiếu/hỏng được ghi lại thành chênh lệch trên phiếu để quản lý xử lý.
    /// </summary>
    public async Task ReceiveAsync(long id, IDictionary<long, decimal> receivedByAllocation, string? note, int userId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var t = await LockAsync(id);
        if (t.Status != DocStatus.InTransit)
            throw new BusinessException("Chỉ nhận hàng được với phiếu đang ở trạng thái Đang vận chuyển.");

        var (lines, allocations, rowsById, products) = await LoadForPostingAsync(id);
        var lineById = lines.ToDictionary(l => l.Id);

        foreach (var a in allocations)
        {
            if (!receivedByAllocation.TryGetValue(a.Id, out var qty))
                qty = a.Qty;
            var p = products[lineById[a.TransferLineId].ProductId];
            if (qty < 0)
                throw new BusinessException($"Số thực nhận của {p.Sku} không được âm.");
            if (qty > a.Qty)
                throw new BusinessException($"Số thực nhận của {p.Sku} ({Fmt.Num(qty)}) không được lớn hơn số đã xuất ({Fmt.Num(a.Qty)}).");
            a.ReceivedQty = qty;
        }

        var shortage = allocations.Any(a => a.ReceivedQty < a.Qty);
        if (shortage && string.IsNullOrWhiteSpace(note))
            throw new BusinessException("Có dòng nhận thiếu: vui lòng ghi chú lý do (thiếu, hỏng...) để quản lý xử lý.");

        await stock.EnsurePeriodOpenAsync(DateTime.Today);
        await stock.EnsureNotLockedByCountAsync(t.ToWarehouseId,
            lines.Select(l => (l.ProductId, l.ToLocationId)));

        ReceiveCore(t, lines, allocations, rowsById, userId, note);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>Hủy phiếu chưa xuất hàng; nếu đã duyệt thì trả lại phần giữ chỗ.</summary>
    public async Task CancelAsync(long id)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var t = await LockAsync(id);
        if (t.Status is DocStatus.InTransit or DocStatus.Posted or DocStatus.Cancelled)
            throw new BusinessException("Phiếu đã xuất hàng, đã hoàn tất hoặc đã hủy thì không hủy được nữa.");

        if (t.Status == DocStatus.Approved)
        {
            var (_, allocations, rowsById, _) = await LoadForPostingAsync(id);
            foreach (var a in allocations)
            {
                var row = rowsById[a.InventoryId];
                row.QtyReserved = Math.Max(0, row.QtyReserved - a.Qty);
                row.UpdatedAt = DateTime.UtcNow;
            }
            db.StockTransferAllocations.RemoveRange(allocations);
        }

        t.Status = DocStatus.Cancelled;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    // ------------------------------------------------------------------

    private void ReceiveCore(
        StockTransfer t, List<StockTransferLine> lines, List<StockTransferAllocation> allocations,
        Dictionary<long, InventoryItem> rowsById, int userId, string? note)
    {
        var lineById = lines.ToDictionary(l => l.Id);
        var rowsByProduct = rowsById.Values.GroupBy(r => r.ProductId).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var a in allocations.Where(a => a.ReceivedQty > 0))
        {
            var line = lineById[a.TransferLineId];
            var qty = a.ReceivedQty!.Value;

            // Vị trí cất ở kho đến: theo dòng phiếu; chuyển khác kho mà không chọn thì để trống
            var toLocationId = line.ToLocationId;

            var list = rowsByProduct.TryGetValue(line.ProductId, out var l) ? l : rowsByProduct[line.ProductId] = new();
            var row = list.FirstOrDefault(x =>
                x.WarehouseId == t.ToWarehouseId && x.LocationId == toLocationId && x.LotId == a.LotId);
            if (row == null)
            {
                row = new InventoryItem
                {
                    WarehouseId = t.ToWarehouseId,
                    LocationId = toLocationId,
                    ProductId = line.ProductId,
                    LotId = a.LotId
                };
                db.Inventory.Add(row);
                list.Add(row);
            }
            row.QtyOnHand += qty;
            row.UpdatedAt = DateTime.UtcNow;

            db.InventoryTransactions.Add(new InventoryTransaction
            {
                TransDate = DateTime.Today,
                WarehouseId = t.ToWarehouseId,
                LocationId = toLocationId,
                ProductId = line.ProductId,
                LotId = a.LotId,
                TransType = TransType.TransferIn,
                RefType = "TR",
                RefId = t.Id,
                RefLineId = line.Id,
                RefNo = t.TransferNo,
                QtyChange = qty,
                UnitCost = a.UnitCost,
                CreatedById = userId
            });
        }

        t.Status = DocStatus.Posted;
        t.ReceivedById = userId;
        t.ReceivedAt = DateTime.UtcNow;
        t.ReceiveNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    private async Task<(List<StockTransferLine> Lines, List<StockTransferAllocation> Allocations,
        Dictionary<long, InventoryItem> RowsById, Dictionary<int, Product> Products)> LoadForPostingAsync(long id)
    {
        var lines = await db.StockTransferLines.Where(l => l.TransferId == id).OrderBy(l => l.Id).ToListAsync();
        var stockRows = await stock.LockStockAsync(lines.Select(l => l.ProductId));
        var rowsById = stockRows.Values.SelectMany(v => v).ToDictionary(v => v.Id);
        var productIds = stockRows.Keys.ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var lineIds = lines.Select(l => l.Id).ToList();
        var allocations = await db.StockTransferAllocations
            .Where(a => lineIds.Contains(a.TransferLineId))
            .OrderBy(a => a.Id)
            .ToListAsync();
        return (lines, allocations, rowsById, products);
    }

    private async Task<StockTransfer> LockAsync(long id) =>
        await db.StockTransfers
            .FromSqlInterpolated($"SELECT * FROM dbo.StockTransfers WITH (UPDLOCK, ROWLOCK) WHERE Id = {id}")
            .SingleOrDefaultAsync()
        ?? throw new BusinessException("Không tìm thấy phiếu chuyển kho.");
}
