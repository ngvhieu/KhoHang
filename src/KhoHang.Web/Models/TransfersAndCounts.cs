using System.ComponentModel.DataAnnotations;

namespace KhoHang.Web.Models;

// =====================================================================
// CHUYỂN KHO
// =====================================================================

/// <summary>
/// Phiếu chuyển kho hai bước: kho đi xuất (tồn kho đi giảm, phiếu sang Đang vận chuyển)
/// rồi kho đến xác nhận số thực nhận (tồn kho đến tăng). Cùng một kho = chuyển vị trí (đổi ô kệ),
/// hoàn tất ngay khi xuất.
/// </summary>
public class StockTransfer
{
    public long Id { get; set; }

    [MaxLength(30)]
    public string TransferNo { get; set; } = "";

    public DateTime TransferDate { get; set; }

    public int FromWarehouseId { get; set; }
    public Warehouse? FromWarehouse { get; set; }

    public int ToWarehouseId { get; set; }
    public Warehouse? ToWarehouse { get; set; }

    public DocStatus Status { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

    [MaxLength(500)]
    public string? RejectReason { get; set; }

    /// <summary>Ghi chú khi nhận hàng (thiếu, hỏng...).</summary>
    [MaxLength(500)]
    public string? ReceiveNote { get; set; }

    public int CreatedById { get; set; }
    public AppUser? CreatedByUser { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int? ApprovedById { get; set; }
    public AppUser? ApprovedByUser { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public int? ShippedById { get; set; }
    public AppUser? ShippedByUser { get; set; }
    public DateTime? ShippedAt { get; set; }

    public int? ReceivedById { get; set; }
    public AppUser? ReceivedByUser { get; set; }
    public DateTime? ReceivedAt { get; set; }

    public bool IsInternalMove => FromWarehouseId == ToWarehouseId;

    public List<StockTransferLine> Lines { get; set; } = new();
}

public class StockTransferLine
{
    public long Id { get; set; }

    public long TransferId { get; set; }
    public StockTransfer? Transfer { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    /// <summary>Vị trí lấy hàng ở kho đi (không bắt buộc; bỏ trống thì tự chọn theo FEFO).</summary>
    public int? FromLocationId { get; set; }
    public Location? FromLocation { get; set; }

    /// <summary>Vị trí cất hàng ở kho đến (không bắt buộc).</summary>
    public int? ToLocationId { get; set; }
    public Location? ToLocation { get; set; }

    public decimal Qty { get; set; }

    /// <summary>Đơn vị tính trên dòng phiếu; null = đơn vị cơ bản của mặt hàng.</summary>
    public int? UnitId { get; set; }
    public Unit? Unit { get; set; }

    /// <summary>Số đơn vị cơ bản trong 1 đơn vị của dòng, chốt khi lưu phiếu.</summary>
    public decimal ConversionRate { get; set; } = 1;

    /// <summary>Số lượng quy về đơn vị cơ bản (dùng cho mọi tính toán tồn kho).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal BaseQty => Qty * ConversionRate;

    public List<StockTransferAllocation> Allocations { get; set; } = new();
}

/// <summary>Phần hàng của một dòng chuyển kho lấy từ một dòng tồn (lô – vị trí) ở kho đi.</summary>
public class StockTransferAllocation
{
    public long Id { get; set; }

    public long TransferLineId { get; set; }
    public StockTransferLine? TransferLine { get; set; }

    /// <summary>Dòng tồn ở kho đi.</summary>
    public long InventoryId { get; set; }
    public InventoryItem? Inventory { get; set; }

    public int? LotId { get; set; }
    public Lot? Lot { get; set; }

    public decimal Qty { get; set; }

    /// <summary>Số kho đến thực nhận; null khi chưa nhận.</summary>
    public decimal? ReceivedQty { get; set; }

    /// <summary>Giá vốn bình quân tại thời điểm xuất.</summary>
    public decimal UnitCost { get; set; }
}

// =====================================================================
// KIỂM KÊ VÀ ĐIỀU CHỈNH
// =====================================================================

public enum CountStatus : byte
{
    [Display(Name = "Đang đếm")] Counting = 0,
    [Display(Name = "Chờ duyệt")] Pending = 1,
    [Display(Name = "Hoàn tất")] Completed = 3,
    [Display(Name = "Đã hủy")] Cancelled = 9
}

/// <summary>
/// Đợt kiểm kê. Khi mở đợt, hệ thống chốt số tồn sổ sách vào các dòng và tạm khóa ghi sổ
/// nhập/xuất/chuyển kho trong phạm vi (kho, vị trí, nhóm hàng) cho tới khi đợt hoàn tất hoặc bị hủy.
/// </summary>
public class StockCount
{
    public long Id { get; set; }

    [MaxLength(30)]
    public string CountNo { get; set; } = "";

    public DateTime CountDate { get; set; }

    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    /// <summary>Phạm vi theo vị trí; null = toàn kho.</summary>
    public int? LocationId { get; set; }
    public Location? Location { get; set; }

    /// <summary>Phạm vi theo nhóm hàng; null = mọi nhóm.</summary>
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }

    public CountStatus Status { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

    [MaxLength(500)]
    public string? RejectReason { get; set; }

    public int CreatedById { get; set; }
    public AppUser? CreatedByUser { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int? SubmittedById { get; set; }
    public AppUser? SubmittedByUser { get; set; }
    public DateTime? SubmittedAt { get; set; }

    public int? ApprovedById { get; set; }
    public AppUser? ApprovedByUser { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public long? AdjustmentId { get; set; }
    public StockAdjustment? Adjustment { get; set; }

    public bool IsOpen => Status is CountStatus.Counting or CountStatus.Pending;

    public List<StockCountLine> Lines { get; set; } = new();
}

public class StockCountLine
{
    public long Id { get; set; }

    public long CountId { get; set; }
    public StockCount? Count { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int? LocationId { get; set; }
    public Location? Location { get; set; }

    public int? LotId { get; set; }
    public Lot? Lot { get; set; }

    /// <summary>Số tồn sổ sách chốt lúc mở đợt (0 với dòng phát hiện thêm khi đếm).</summary>
    public decimal SystemQty { get; set; }

    /// <summary>Số đếm thực tế; null = chưa đếm.</summary>
    public decimal? CountedQty { get; set; }

    /// <summary>Số lần đã nhập số đếm (lớn hơn 1 nghĩa là đã đếm lại).</summary>
    public int CountTimes { get; set; }

    /// <summary>Dòng được thêm trong lúc đếm (không có trong sổ sách).</summary>
    public bool IsAdded { get; set; }

    [MaxLength(200)]
    public string? Note { get; set; }

    public decimal? DiffQty => CountedQty.HasValue ? CountedQty.Value - SystemQty : null;
}

/// <summary>Phiếu điều chỉnh tồn kho (hiện được sinh tự động khi duyệt đợt kiểm kê).</summary>
public class StockAdjustment
{
    public long Id { get; set; }

    [MaxLength(30)]
    public string AdjustmentNo { get; set; } = "";

    public DateTime AdjustmentDate { get; set; }

    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    public long? StockCountId { get; set; }

    public DocStatus Status { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

    public int CreatedById { get; set; }
    public AppUser? CreatedByUser { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? PostedAt { get; set; }

    public List<StockAdjustmentLine> Lines { get; set; } = new();
}

public class StockAdjustmentLine
{
    public long Id { get; set; }

    public long AdjustmentId { get; set; }
    public StockAdjustment? Adjustment { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int? LocationId { get; set; }
    public Location? Location { get; set; }

    public int? LotId { get; set; }
    public Lot? Lot { get; set; }

    /// <summary>Dương = tăng tồn, âm = giảm tồn.</summary>
    public decimal QtyChange { get; set; }

    public decimal UnitCost { get; set; }
}
