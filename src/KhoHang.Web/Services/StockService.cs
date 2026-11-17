using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Services;

/// <summary>
/// Toàn bộ nghiệp vụ làm thay đổi trạng thái phiếu và số tồn.
/// Quy tắc: tồn kho chỉ thay đổi khi ghi sổ; mỗi lần ghi sổ cập nhật bảng Inventory và sổ cái
/// InventoryTransactions trong cùng một transaction, và khóa các dòng tồn của mặt hàng liên quan
/// (UPDLOCK, HOLDLOCK) để hai người thao tác cùng lúc không làm tồn âm hay sai giá vốn.
/// </summary>
public class StockService(AppDbContext db)
{
    // =====================================================================
    // PHIẾU NHẬP
    // =====================================================================

    public async Task SubmitReceiptAsync(long id)
    {
        var r = await db.GoodsReceipts.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu nhập.");
        if (r.Status != DocStatus.Draft)
            throw new BusinessException("Chỉ gửi duyệt được phiếu ở trạng thái Nháp.");
        if (r.Lines.Count == 0)
            throw new BusinessException("Phiếu chưa có dòng hàng nào.");

        r.Status = DocStatus.Pending;
        r.RejectReason = null;
        await db.SaveChangesAsync();
    }

    public async Task ApproveReceiptAsync(long id, int userId, bool isAdmin)
    {
        var r = await db.GoodsReceipts.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu nhập.");
        EnsureCanApprove(r.Status, r.CreatedById, userId, isAdmin);

        r.Status = DocStatus.Approved;
        r.ApprovedById = userId;
        r.ApprovedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task RejectReceiptAsync(long id, string? reason)
    {
        var r = await db.GoodsReceipts.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu nhập.");
        if (r.Status != DocStatus.Pending)
            throw new BusinessException("Chỉ từ chối được phiếu đang Chờ duyệt.");

        r.Status = DocStatus.Draft;
        r.RejectReason = string.IsNullOrWhiteSpace(reason) ? "Không ghi lý do" : reason.Trim();
        await db.SaveChangesAsync();
    }

    public async Task CancelReceiptAsync(long id)
    {
        var r = await db.GoodsReceipts.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu nhập.");
        if (r.Status is DocStatus.Posted or DocStatus.Cancelled)
            throw new BusinessException("Phiếu đã ghi sổ hoặc đã hủy thì không hủy được nữa.");

        r.Status = DocStatus.Cancelled;
        await db.SaveChangesAsync();
    }

    public async Task DeleteReceiptAsync(long id)
    {
        var r = await db.GoodsReceipts.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu nhập.");
        if (r.Status != DocStatus.Draft)
            throw new BusinessException("Chỉ xóa được phiếu Nháp.");

        db.GoodsReceipts.Remove(r);
        await db.SaveChangesAsync();
    }

    /// <summary>Ghi sổ phiếu nhập: tạo lô mới nếu cần, tính lại giá vốn bình quân, cộng tồn, ghi sổ cái.</summary>
    public async Task PostReceiptAsync(long id, int userId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var r = await db.GoodsReceipts
            .FromSqlInterpolated($"SELECT * FROM dbo.GoodsReceipts WITH (UPDLOCK, ROWLOCK) WHERE Id = {id}")
            .SingleOrDefaultAsync()
            ?? throw new BusinessException("Không tìm thấy phiếu nhập.");
        if (r.Status != DocStatus.Approved)
            throw new BusinessException("Phiếu phải ở trạng thái Đã duyệt mới ghi sổ được.");

        var lines = await db.GoodsReceiptLines.Where(l => l.ReceiptId == id).OrderBy(l => l.Id).ToListAsync();
        if (lines.Count == 0)
            throw new BusinessException("Phiếu chưa có dòng hàng nào.");
        await EnsurePeriodOpenAsync(r.ReceiptDate);
        await EnsureNotLockedByCountAsync(r.WarehouseId, lines.Select(l => (l.ProductId, l.LocationId)));

        // Khóa tồn kho của các mặt hàng TRƯỚC khi đọc giá vốn để số liệu không bị thay đổi giữa chừng
        var stock = await LockStockAsync(lines.Select(l => l.ProductId));
        var productIds = stock.Keys.ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        foreach (var line in lines)
        {
            var product = products[line.ProductId];

            int? lotId = null;
            if (!string.IsNullOrWhiteSpace(line.LotNo))
                lotId = (await GetOrCreateLotAsync(product.Id, line.LotNo.Trim(), line.ExpDate)).Id;
            else if (product.TrackLot)
                throw new BusinessException($"Mặt hàng {product.Sku} yêu cầu nhập số lô.");

            var rows = stock[product.Id];

            // Giá vốn bình quân gia quyền trên toàn bộ tồn của mặt hàng (mọi kho)
            var currentQty = rows.Sum(x => x.QtyOnHand);
            // Quy về đơn vị cơ bản: số lượng × hệ số, đơn giá ÷ hệ số
            var baseQty = line.BaseQty;
            var baseCost = line.ConversionRate == 0 ? line.UnitCost : Math.Round(line.UnitCost / line.ConversionRate, 4);
            var newQty = currentQty + baseQty;
            if (newQty > 0)
                product.AvgCost = Math.Round((currentQty * product.AvgCost + baseQty * baseCost) / newQty, 4);

            var row = rows.FirstOrDefault(x =>
                x.WarehouseId == r.WarehouseId && x.LocationId == line.LocationId && x.LotId == lotId);
            if (row == null)
            {
                row = new InventoryItem
                {
                    WarehouseId = r.WarehouseId,
                    LocationId = line.LocationId,
                    ProductId = product.Id,
                    LotId = lotId
                };
                db.Inventory.Add(row);
                rows.Add(row);
            }

            row.QtyOnHand += baseQty;
            row.UpdatedAt = DateTime.UtcNow;

            db.InventoryTransactions.Add(new InventoryTransaction
            {
                TransDate = r.ReceiptDate.Date,
                WarehouseId = r.WarehouseId,
                LocationId = line.LocationId,
                ProductId = product.Id,
                LotId = lotId,
                TransType = TransType.Receipt,
                RefType = "GR",
                RefId = r.Id,
                RefLineId = line.Id,
                RefNo = r.ReceiptNo,
                QtyChange = baseQty,
                UnitCost = baseCost,
                CreatedById = userId
            });
        }

        r.Status = DocStatus.Posted;
        r.PostedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    // =====================================================================
    // PHIẾU XUẤT
    // =====================================================================

    public async Task SubmitIssueAsync(long id)
    {
        var x = await db.GoodsIssues.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu xuất.");
        if (x.Status != DocStatus.Draft)
            throw new BusinessException("Chỉ gửi duyệt được phiếu ở trạng thái Nháp.");
        if (x.Lines.Count == 0)
            throw new BusinessException("Phiếu chưa có dòng hàng nào.");

        x.Status = DocStatus.Pending;
        x.RejectReason = null;
        await db.SaveChangesAsync();
    }

    public async Task RejectIssueAsync(long id, string? reason)
    {
        var x = await db.GoodsIssues.FirstOrDefaultAsync(i => i.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu xuất.");
        if (x.Status != DocStatus.Pending)
            throw new BusinessException("Chỉ từ chối được phiếu đang Chờ duyệt.");

        x.Status = DocStatus.Draft;
        x.RejectReason = string.IsNullOrWhiteSpace(reason) ? "Không ghi lý do" : reason.Trim();
        await db.SaveChangesAsync();
    }

    public async Task DeleteIssueAsync(long id)
    {
        var x = await db.GoodsIssues.FirstOrDefaultAsync(i => i.Id == id)
                ?? throw new BusinessException("Không tìm thấy phiếu xuất.");
        if (x.Status != DocStatus.Draft)
            throw new BusinessException("Chỉ xóa được phiếu Nháp.");

        db.GoodsIssues.Remove(x);
        await db.SaveChangesAsync();
    }

    /// <summary>Duyệt phiếu xuất và giữ chỗ hàng: phân bổ từng dòng vào các lô theo FEFO (hết hạn trước xuất trước).</summary>
    public async Task ApproveIssueAsync(long id, int userId, bool isAdmin)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var issue = await LockIssueAsync(id);
        EnsureCanApprove(issue.Status, issue.CreatedById, userId, isAdmin);

        var lines = await db.GoodsIssueLines.Where(l => l.IssueId == id).OrderBy(l => l.Id).ToListAsync();
        if (lines.Count == 0)
            throw new BusinessException("Phiếu chưa có dòng hàng nào.");

        var stock = await LockStockAsync(lines.Select(l => l.ProductId));
        var productIds = stock.Keys.ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        foreach (var line in lines)
        {
            var candidates = stock[line.ProductId]
                .Where(s => s.WarehouseId == issue.WarehouseId)
                .Where(s => line.LocationId == null || s.LocationId == line.LocationId)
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
                db.GoodsIssueAllocations.Add(new GoodsIssueAllocation
                {
                    IssueLineId = line.Id,
                    InventoryId = row.Id,
                    Qty = take
                });
                remaining -= take;
                if (remaining <= 0) break;
            }

            if (remaining > 0)
            {
                var p = products[line.ProductId];
                throw new BusinessException(
                    $"Không đủ tồn khả dụng cho {p.Sku} - {p.Name}: còn thiếu {Fmt.Num(remaining)}.");
            }
        }

        issue.Status = DocStatus.Approved;
        issue.ApprovedById = userId;
        issue.ApprovedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>Ghi sổ phiếu xuất: trừ tồn theo phần đã giữ chỗ, giải phóng giữ chỗ, ghi giá vốn xuất.</summary>
    public async Task PostIssueAsync(long id, int userId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var issue = await LockIssueAsync(id);
        if (issue.Status != DocStatus.Approved)
            throw new BusinessException("Phiếu phải ở trạng thái Đã duyệt mới ghi sổ được.");

        var lines = await db.GoodsIssueLines.Where(l => l.IssueId == id).ToListAsync();
        var stock = await LockStockAsync(lines.Select(l => l.ProductId));
        var rowsById = stock.Values.SelectMany(v => v).ToDictionary(v => v.Id);
        var productIds = stock.Keys.ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var lineById = lines.ToDictionary(l => l.Id);

        var lineIds = lines.Select(l => l.Id).ToList();
        var allocations = await db.GoodsIssueAllocations
            .Where(a => lineIds.Contains(a.IssueLineId))
            .OrderBy(a => a.Id)
            .ToListAsync();
        await EnsurePeriodOpenAsync(issue.IssueDate);
        await EnsureNotLockedByCountAsync(issue.WarehouseId,
            allocations.Select(a => (rowsById[a.InventoryId].ProductId, rowsById[a.InventoryId].LocationId)));

        foreach (var a in allocations)
        {
            var row = rowsById[a.InventoryId];
            var line = lineById[a.IssueLineId];
            var product = products[line.ProductId];

            if (row.QtyOnHand < a.Qty)
                throw new BusinessException($"Tồn thực tế của {product.Sku} không còn đủ để xuất. Hãy kiểm tra lại tồn kho.");

            row.QtyOnHand -= a.Qty;
            row.QtyReserved = Math.Max(0, row.QtyReserved - a.Qty);
            row.UpdatedAt = DateTime.UtcNow;

            db.InventoryTransactions.Add(new InventoryTransaction
            {
                TransDate = issue.IssueDate.Date,
                WarehouseId = row.WarehouseId,
                LocationId = row.LocationId,
                ProductId = row.ProductId,
                LotId = row.LotId,
                TransType = TransType.Issue,
                RefType = "GI",
                RefId = issue.Id,
                RefLineId = line.Id,
                RefNo = issue.IssueNo,
                QtyChange = -a.Qty,
                UnitCost = product.AvgCost,
                CreatedById = userId
            });
        }

        issue.Status = DocStatus.Posted;
        issue.PostedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>Hủy phiếu xuất chưa ghi sổ; nếu đã duyệt thì trả lại phần giữ chỗ.</summary>
    public async Task CancelIssueAsync(long id)
    {
        await using var tx = await db.Database.BeginTransactionAsync();

        var issue = await LockIssueAsync(id);
        if (issue.Status is DocStatus.Posted or DocStatus.Cancelled)
            throw new BusinessException("Phiếu đã ghi sổ hoặc đã hủy thì không hủy được nữa.");

        if (issue.Status == DocStatus.Approved)
        {
            var lines = await db.GoodsIssueLines.Where(l => l.IssueId == id).ToListAsync();
            var stock = await LockStockAsync(lines.Select(l => l.ProductId));
            var rowsById = stock.Values.SelectMany(v => v).ToDictionary(v => v.Id);
            var lineIds = lines.Select(l => l.Id).ToList();
            var allocations = await db.GoodsIssueAllocations.Where(a => lineIds.Contains(a.IssueLineId)).ToListAsync();

            foreach (var a in allocations)
            {
                var row = rowsById[a.InventoryId];
                row.QtyReserved = Math.Max(0, row.QtyReserved - a.Qty);
                row.UpdatedAt = DateTime.UtcNow;
            }
            db.GoodsIssueAllocations.RemoveRange(allocations);
        }

        issue.Status = DocStatus.Cancelled;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    // =====================================================================
    // TRA CỨU
    // =====================================================================

    /// <summary>Tồn khả dụng = tồn thực - đã giữ chỗ, trong một kho.</summary>
    public Task<decimal> GetAvailableAsync(int warehouseId, int productId) =>
        db.Inventory
            .Where(x => x.WarehouseId == warehouseId && x.ProductId == productId)
            .SumAsync(x => x.QtyOnHand - x.QtyReserved);

    // =====================================================================
    // HÀM PHỤ
    // =====================================================================

    internal static void EnsureCanApprove(DocStatus status, int createdById, int userId, bool isAdmin)
    {
        if (status != DocStatus.Pending)
            throw new BusinessException("Chỉ duyệt được phiếu đang Chờ duyệt.");
        if (createdById == userId && !isAdmin)
            throw new BusinessException("Bạn không được tự duyệt phiếu do chính mình lập.");
    }

    /// <summary>
    /// Chặn ghi sổ khi một đợt kiểm kê đang mở bao trùm hàng/vị trí liên quan
    /// (đợt kiểm kê đã chốt số sổ sách nên tồn trong phạm vi không được thay đổi).
    /// </summary>
    internal async Task EnsurePeriodOpenAsync(DateTime docDate)
    {
        var lastEnd = await db.ClosedPeriods.OrderByDescending(p => p.PeriodEnd).Select(p => (DateTime?)p.PeriodEnd).FirstOrDefaultAsync();
        if (lastEnd != null && docDate.Date <= lastEnd.Value)
            throw new BusinessException(
                $"Sổ kho đã khóa tới hết ngày {Fmt.Date(lastEnd)}. Chứng từ ngày {Fmt.Date(docDate)} không ghi sổ được; " +
                "hãy đổi ngày chứng từ sang kỳ đang mở hoặc nhờ quản trị mở lại sổ.");
    }

    internal async Task EnsureNotLockedByCountAsync(int warehouseId, IEnumerable<(int ProductId, int? LocationId)> items)
    {
        var counts = await db.StockCounts
            .Where(c => c.WarehouseId == warehouseId && (c.Status == CountStatus.Counting || c.Status == CountStatus.Pending))
            .Select(c => new { c.CountNo, c.LocationId, c.CategoryId })
            .ToListAsync();
        if (counts.Count == 0) return;

        var list = items.ToList();
        var productIds = list.Select(i => i.ProductId).Distinct().ToList();
        var categories = await db.Products.Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.CategoryId);

        foreach (var c in counts)
        foreach (var it in list)
        {
            if (c.CategoryId != null && categories.GetValueOrDefault(it.ProductId) != c.CategoryId) continue;
            if (c.LocationId != null && it.LocationId != c.LocationId) continue;
            throw new BusinessException(
                $"Kho đang kiểm kê (đợt {c.CountNo}) nên tạm khóa nhập, xuất, chuyển kho trong phạm vi kiểm kê. " +
                "Hãy chờ đợt kiểm kê hoàn tất hoặc bị hủy.");
        }
    }

    private async Task<GoodsIssue> LockIssueAsync(long id) =>
        await db.GoodsIssues
            .FromSqlInterpolated($"SELECT * FROM dbo.GoodsIssues WITH (UPDLOCK, ROWLOCK) WHERE Id = {id}")
            .SingleOrDefaultAsync()
        ?? throw new BusinessException("Không tìm thấy phiếu xuất.");

    /// <summary>
    /// Khóa toàn bộ dòng tồn của các mặt hàng (mọi kho) cho tới hết transaction.
    /// Khóa theo thứ tự ProductId tăng dần để tránh deadlock giữa hai phiếu.
    /// </summary>
    internal async Task<Dictionary<int, List<InventoryItem>>> LockStockAsync(IEnumerable<int> productIds)
    {
        var result = new Dictionary<int, List<InventoryItem>>();
        foreach (var pid in productIds.Distinct().OrderBy(x => x))
        {
            result[pid] = await db.Inventory
                .FromSqlInterpolated($"SELECT * FROM dbo.Inventory WITH (UPDLOCK, HOLDLOCK) WHERE ProductId = {pid}")
                .Include(x => x.Lot)
                .ToListAsync();
        }
        return result;
    }

    internal async Task<Lot> GetOrCreateLotAsync(int productId, string lotNo, DateTime? expDate)
    {
        var lot = db.Lots.Local.FirstOrDefault(l => l.ProductId == productId && l.LotNo == lotNo)
                  ?? await db.Lots.FirstOrDefaultAsync(l => l.ProductId == productId && l.LotNo == lotNo);

        if (lot == null)
        {
            lot = new Lot { ProductId = productId, LotNo = lotNo, ExpDate = expDate?.Date };
            db.Lots.Add(lot);
            await db.SaveChangesAsync(); // lấy LotId; vẫn nằm trong transaction đang mở
        }
        else if (lot.ExpDate == null && expDate != null)
        {
            lot.ExpDate = expDate.Value.Date;
        }

        return lot;
    }
}
