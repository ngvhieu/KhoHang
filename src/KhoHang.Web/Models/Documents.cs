using System.ComponentModel.DataAnnotations;

namespace KhoHang.Web.Models;

public class GoodsReceipt
{
    public long Id { get; set; }

    [MaxLength(30)]
    public string ReceiptNo { get; set; } = "";

    public DateTime ReceiptDate { get; set; }

    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    public ReceiptType ReceiptType { get; set; }

    public int? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }

    public DocStatus Status { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

    [MaxLength(500)]
    public string? RejectReason { get; set; }

    public int CreatedById { get; set; }
    public AppUser? CreatedByUser { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int? ApprovedById { get; set; }
    public AppUser? ApprovedByUser { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public DateTime? PostedAt { get; set; }

    public List<GoodsReceiptLine> Lines { get; set; } = new();
}

public class GoodsReceiptLine
{
    public long Id { get; set; }

    public long ReceiptId { get; set; }
    public GoodsReceipt? Receipt { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int? LocationId { get; set; }
    public Location? Location { get; set; }

    [MaxLength(50)]
    public string? LotNo { get; set; }

    public DateTime? ExpDate { get; set; }

    public decimal Qty { get; set; }

    /// <summary>Đơn vị tính trên dòng phiếu; null = đơn vị cơ bản của mặt hàng.</summary>
    public int? UnitId { get; set; }
    public Unit? Unit { get; set; }

    /// <summary>Số đơn vị cơ bản trong 1 đơn vị của dòng, chốt khi lưu phiếu.</summary>
    public decimal ConversionRate { get; set; } = 1;

    /// <summary>Số lượng quy về đơn vị cơ bản (dùng cho mọi tính toán tồn kho).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal BaseQty => Qty * ConversionRate;

    /// <summary>Đơn giá nhập theo đơn vị của dòng (giá theo đơn vị cơ bản = UnitCost / ConversionRate).</summary>
    public decimal UnitCost { get; set; }
}

public class GoodsIssue
{
    public long Id { get; set; }

    [MaxLength(30)]
    public string IssueNo { get; set; } = "";

    public DateTime IssueDate { get; set; }

    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    public IssueType IssueType { get; set; }

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public DocStatus Status { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

    [MaxLength(500)]
    public string? RejectReason { get; set; }

    public int CreatedById { get; set; }
    public AppUser? CreatedByUser { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int? ApprovedById { get; set; }
    public AppUser? ApprovedByUser { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public DateTime? PostedAt { get; set; }

    public List<GoodsIssueLine> Lines { get; set; } = new();
}

public class GoodsIssueLine
{
    public long Id { get; set; }

    public long IssueId { get; set; }
    public GoodsIssue? Issue { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    /// <summary>Vị trí muốn lấy hàng (không bắt buộc). Bỏ trống thì hệ thống tự chọn theo FEFO.</summary>
    public int? LocationId { get; set; }
    public Location? Location { get; set; }

    public decimal Qty { get; set; }

    /// <summary>Đơn vị tính trên dòng phiếu; null = đơn vị cơ bản của mặt hàng.</summary>
    public int? UnitId { get; set; }
    public Unit? Unit { get; set; }

    /// <summary>Số đơn vị cơ bản trong 1 đơn vị của dòng, chốt khi lưu phiếu.</summary>
    public decimal ConversionRate { get; set; } = 1;

    /// <summary>Số lượng quy về đơn vị cơ bản (dùng cho mọi tính toán tồn kho).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal BaseQty => Qty * ConversionRate;

    /// <summary>Đơn giá bán theo đơn vị của dòng.</summary>
    public decimal UnitPrice { get; set; }

    public List<GoodsIssueAllocation> Allocations { get; set; } = new();
}

/// <summary>Phần hàng được giữ chỗ cho một dòng phiếu xuất: lấy bao nhiêu từ dòng tồn (kho – vị trí – lô) nào.</summary>
public class GoodsIssueAllocation
{
    public long Id { get; set; }

    public long IssueLineId { get; set; }
    public GoodsIssueLine? IssueLine { get; set; }

    public long InventoryId { get; set; }
    public InventoryItem? Inventory { get; set; }

    public decimal Qty { get; set; }
}
