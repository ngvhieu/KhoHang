namespace KhoHang.Web.Models;

/// <summary>
/// Tháng đã khóa sổ. Sau khi khóa, không ghi sổ được chứng từ có ngày thuộc tháng này hoặc trước đó.
/// </summary>
public class ClosedPeriod
{
    public int Id { get; set; }

    /// <summary>Ngày đầu tháng.</summary>
    public DateTime PeriodStart { get; set; }

    /// <summary>Ngày cuối tháng.</summary>
    public DateTime PeriodEnd { get; set; }

    public int ClosedById { get; set; }
    public AppUser? ClosedByUser { get; set; }
    public DateTime ClosedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Số dư chốt cuối tháng theo kho – mặt hàng, làm tồn đầu kỳ cho báo cáo các tháng sau.</summary>
public class PeriodBalance
{
    public long Id { get; set; }

    public DateTime PeriodEnd { get; set; }

    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public decimal Qty { get; set; }

    /// <summary>Giá trị tồn = tổng (số lượng × đơn giá) trên sổ cái tới cuối tháng.</summary>
    public decimal Value { get; set; }
}
