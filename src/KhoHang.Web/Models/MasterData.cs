using System.ComponentModel.DataAnnotations;

namespace KhoHang.Web.Models;

public class Category
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên nhóm hàng")]
    [MaxLength(200)]
    [Display(Name = "Tên nhóm")]
    public string Name { get; set; } = "";

    [Display(Name = "Nhóm cha")]
    public int? ParentId { get; set; }
    public Category? Parent { get; set; }
}

public class Unit
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã đơn vị")]
    [MaxLength(20)]
    [Display(Name = "Mã")]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập tên đơn vị")]
    [MaxLength(50)]
    [Display(Name = "Tên đơn vị")]
    public string Name { get; set; } = "";
}

public class Product
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã hàng")]
    [MaxLength(50)]
    [Display(Name = "Mã hàng (SKU)")]
    public string Sku { get; set; } = "";

    [MaxLength(50)]
    [Display(Name = "Mã vạch")]
    public string? Barcode { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên hàng")]
    [MaxLength(300)]
    [Display(Name = "Tên hàng")]
    public string Name { get; set; } = "";

    [Display(Name = "Nhóm hàng")]
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn đơn vị tính")]
    [Display(Name = "Đơn vị tính")]
    public int UnitId { get; set; }
    public Unit? Unit { get; set; }

    [Display(Name = "Quản lý theo lô")]
    public bool TrackLot { get; set; }

    [Display(Name = "Quản lý hạn dùng")]
    public bool TrackExpiry { get; set; }

    [Range(typeof(decimal), "0", "999999999", ErrorMessage = "Tồn tối thiểu không hợp lệ")]
    [Display(Name = "Tồn tối thiểu")]
    public decimal MinStock { get; set; }

    [Range(typeof(decimal), "0", "999999999", ErrorMessage = "Tồn tối đa không hợp lệ")]
    [Display(Name = "Tồn tối đa")]
    public decimal? MaxStock { get; set; }

    /// <summary>Giá vốn bình quân gia quyền, tính lại mỗi lần ghi sổ phiếu nhập.</summary>
    [Display(Name = "Giá vốn bình quân")]
    public decimal AvgCost { get; set; }

    [Display(Name = "Đang sử dụng")]
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Đơn vị quy đổi của mặt hàng, ví dụ 1 thùng = 24 chai. Tồn kho luôn lưu theo đơn vị cơ bản.</summary>
public class ProductUnit
{
    public int Id { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int UnitId { get; set; }
    public Unit? Unit { get; set; }

    /// <summary>Số đơn vị cơ bản trong 1 đơn vị này.</summary>
    public decimal ConversionRate { get; set; }

    /// <summary>Mã vạch riêng của đơn vị (ví dụ mã vạch trên thùng).</summary>
    [MaxLength(50)]
    public string? Barcode { get; set; }
}

public class Warehouse
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã kho")]
    [MaxLength(20)]
    [Display(Name = "Mã kho")]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập tên kho")]
    [MaxLength(200)]
    [Display(Name = "Tên kho")]
    public string Name { get; set; } = "";

    [MaxLength(500)]
    [Display(Name = "Địa chỉ")]
    public string? Address { get; set; }

    [Display(Name = "Đang sử dụng")]
    public bool IsActive { get; set; } = true;

    public List<Location> Locations { get; set; } = new();
}

/// <summary>Vị trí trong kho (khu, kệ, ô). Bản MVP dùng danh sách phẳng theo mã, ví dụ A-01-02.</summary>
public class Location
{
    public int Id { get; set; }

    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã vị trí")]
    [MaxLength(30)]
    [Display(Name = "Mã vị trí")]
    public string Code { get; set; } = "";

    [MaxLength(200)]
    [Display(Name = "Mô tả")]
    public string? Name { get; set; }

    public bool IsActive { get; set; } = true;
}

public abstract class PartnerBase
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã")]
    [MaxLength(30)]
    [Display(Name = "Mã")]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập tên")]
    [MaxLength(300)]
    [Display(Name = "Tên")]
    public string Name { get; set; } = "";

    [MaxLength(20)]
    [Display(Name = "Mã số thuế")]
    public string? TaxCode { get; set; }

    [MaxLength(20)]
    [Display(Name = "Điện thoại")]
    public string? Phone { get; set; }

    [MaxLength(200)]
    [EmailAddress(ErrorMessage = "Email không hợp lệ")]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [MaxLength(500)]
    [Display(Name = "Địa chỉ")]
    public string? Address { get; set; }

    [Display(Name = "Đang giao dịch")]
    public bool IsActive { get; set; } = true;
}

public class Supplier : PartnerBase { }

public class Customer : PartnerBase { }
