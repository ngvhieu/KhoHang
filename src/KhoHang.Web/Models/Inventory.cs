using System.ComponentModel.DataAnnotations;

namespace KhoHang.Web.Models;

public class Lot
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }

    [MaxLength(50)]
    public string LotNo { get; set; } = "";

    public DateTime? ExpDate { get; set; }
}

/// <summary>Số tồn hiện tại theo kho – vị trí – hàng – lô. Chỉ được thay đổi bởi StockService.</summary>
public class InventoryItem
{
    public long Id { get; set; }

    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    public int? LocationId { get; set; }
    public Location? Location { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int? LotId { get; set; }
    public Lot? Lot { get; set; }

    public decimal QtyOnHand { get; set; }

    /// <summary>Số lượng đã giữ chỗ cho phiếu xuất đã duyệt nhưng chưa ghi sổ.</summary>
    public decimal QtyReserved { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Sổ cái tồn kho: mỗi biến động một dòng, chỉ thêm, không sửa, không xóa.</summary>
public class InventoryTransaction
{
    public long Id { get; set; }

    /// <summary>Ngày chứng từ.</summary>
    public DateTime TransDate { get; set; }

    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    public int? LocationId { get; set; }
    public Location? Location { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int? LotId { get; set; }
    public Lot? Lot { get; set; }

    public TransType TransType { get; set; }

    /// <summary>GR = phiếu nhập, GI = phiếu xuất.</summary>
    [MaxLength(10)]
    public string RefType { get; set; } = "";

    public long RefId { get; set; }
    public long? RefLineId { get; set; }

    [MaxLength(30)]
    public string RefNo { get; set; } = "";

    /// <summary>Dương = nhập, âm = xuất.</summary>
    public decimal QtyChange { get; set; }

    public decimal UnitCost { get; set; }

    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Bộ đếm số phiếu theo tiền tố và tháng, ví dụ PN-2611.</summary>
public class DocumentSequence
{
    [MaxLength(30)]
    public string Key { get; set; } = "";

    public int LastNumber { get; set; }
}
