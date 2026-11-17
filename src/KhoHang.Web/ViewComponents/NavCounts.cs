using KhoHang.Web.Data;
using KhoHang.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.ViewComponents;

/// <summary>Số việc đang chờ xử lý của từng phân hệ, hiển thị thành badge trên menu bên trái.</summary>
public record NavCounts(int Receipts, int Issues, int Transfers, int InTransit, int Counts)
{
    public static async Task<NavCounts> LoadAsync(AppDbContext db) => new(
        await db.GoodsReceipts.CountAsync(x => x.Status == DocStatus.Pending || x.Status == DocStatus.Approved),
        await db.GoodsIssues.CountAsync(x => x.Status == DocStatus.Pending || x.Status == DocStatus.Approved),
        await db.StockTransfers.CountAsync(x => x.Status == DocStatus.Pending || x.Status == DocStatus.Approved),
        await db.StockTransfers.CountAsync(x => x.Status == DocStatus.InTransit),
        await db.StockCounts.CountAsync(x => x.Status == CountStatus.Counting || x.Status == CountStatus.Pending));
}
