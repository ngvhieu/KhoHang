using System.ComponentModel.DataAnnotations;
using KhoHang.Web.Models;

namespace KhoHang.Web.ViewModels;

public record ProductOption(int Id, string Sku, string? Barcode, string Name, string UnitName, bool TrackLot, bool TrackExpiry);

public record LocationOption(int Id, int WarehouseId, string Code);

/// <summary>Đơn vị quy đổi của một mặt hàng, dùng trên form phiếu.</summary>
public record UnitOption(int Id, string Name, decimal Rate, string? Barcode);

// ---------------- Tài khoản ----------------

public class LoginVm
{
    [Required(ErrorMessage = "Vui lòng nhập tên đăng nhập")]
    [Display(Name = "Tên đăng nhập")]
    public string UserName { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu")]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public class ChangePasswordVm
{
    [Required(ErrorMessage = "Vui lòng nhập mật khẩu hiện tại")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu hiện tại")]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới")]
    [MinLength(8, ErrorMessage = "Mật khẩu mới tối thiểu 8 ký tự")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu mới")]
    public string NewPassword { get; set; } = "";

    [Compare(nameof(NewPassword), ErrorMessage = "Mật khẩu nhập lại không khớp")]
    [DataType(DataType.Password)]
    [Display(Name = "Nhập lại mật khẩu mới")]
    public string ConfirmPassword { get; set; } = "";
}

public class UserFormVm
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên đăng nhập")]
    [MaxLength(50)]
    [RegularExpression(@"^[a-zA-Z0-9._-]+$", ErrorMessage = "Tên đăng nhập chỉ gồm chữ không dấu, số và . _ -")]
    [Display(Name = "Tên đăng nhập")]
    public string UserName { get; set; } = "";

    [Required(ErrorMessage = "Vui lòng nhập họ tên")]
    [MaxLength(100)]
    [Display(Name = "Họ tên")]
    public string FullName { get; set; } = "";

    [MaxLength(200)]
    [EmailAddress(ErrorMessage = "Email không hợp lệ")]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn vai trò")]
    [Display(Name = "Vai trò")]
    public string Role { get; set; } = "";

    [Display(Name = "Đang hoạt động")]
    public bool IsActive { get; set; } = true;

    [MinLength(8, ErrorMessage = "Mật khẩu tối thiểu 8 ký tự")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu")]
    public string? Password { get; set; }

    /// <summary>Kho được giao; để trống = mọi kho.</summary>
    public List<int> WarehouseIds { get; set; } = new();
}

// ---------------- Phiếu nhập ----------------

public class ReceiptFormVm
{
    public long Id { get; set; }
    public string? ReceiptNo { get; set; }
    public string? RejectReason { get; set; }

    [Display(Name = "Ngày nhập")]
    public DateTime ReceiptDate { get; set; } = DateTime.Today;

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn kho")]
    [Display(Name = "Kho nhập")]
    public int WarehouseId { get; set; }

    [Display(Name = "Loại nhập")]
    public ReceiptType ReceiptType { get; set; } = ReceiptType.Purchase;

    [Display(Name = "Nhà cung cấp")]
    public int? SupplierId { get; set; }

    [MaxLength(500)]
    [Display(Name = "Ghi chú")]
    public string? Note { get; set; }

    public List<ReceiptLineVm> Lines { get; set; } = new();
}

public class ReceiptLineVm
{
    public int ProductId { get; set; }
    public int? UnitId { get; set; }
    public int? LocationId { get; set; }
    public string? LotNo { get; set; }
    public DateTime? ExpDate { get; set; }
    public decimal Qty { get; set; }
    public decimal UnitCost { get; set; }
}

// ---------------- Phiếu xuất ----------------

public class IssueFormVm
{
    public long Id { get; set; }
    public string? IssueNo { get; set; }
    public string? RejectReason { get; set; }

    [Display(Name = "Ngày xuất")]
    public DateTime IssueDate { get; set; } = DateTime.Today;

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn kho")]
    [Display(Name = "Kho xuất")]
    public int WarehouseId { get; set; }

    [Display(Name = "Loại xuất")]
    public IssueType IssueType { get; set; } = IssueType.Sale;

    [Display(Name = "Khách hàng")]
    public int? CustomerId { get; set; }

    [MaxLength(500)]
    [Display(Name = "Ghi chú")]
    public string? Note { get; set; }

    public List<IssueLineVm> Lines { get; set; } = new();
}

public class IssueLineVm
{
    public int ProductId { get; set; }
    public int? UnitId { get; set; }
    public int? LocationId { get; set; }
    public decimal Qty { get; set; }
    public decimal UnitPrice { get; set; }
}

// ---------------- Tồn kho, dashboard ----------------

public class StockCardVm
{
    public Product? Product { get; set; }
    public int? ProductId { get; set; }
    public int? WarehouseId { get; set; }
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public decimal Opening { get; set; }
    public decimal TotalIn { get; set; }
    public decimal TotalOut { get; set; }
    public decimal Closing { get; set; }
    public List<StockCardRow> Rows { get; set; } = new();
}

public record StockCardRow(
    DateTime Date, string RefNo, string RefType, long RefId, string WarehouseCode, string? LotNo,
    TransType TransType, decimal QtyIn, decimal QtyOut, decimal Balance, decimal UnitCost);

public record LowStockRow(int ProductId, string Sku, string Name, string UnitName, decimal MinStock, decimal OnHand);

public record ExpiringRow(string Sku, string Name, string WarehouseCode, string LotNo, DateTime ExpDate, decimal Qty);

public record RecentTransRow(DateTime Date, string RefNo, string RefType, long RefId, string Sku, string Name, decimal QtyChange);

public class DashboardVm
{
    public int ProductCount { get; set; }
    public decimal StockValue { get; set; }
    public int PendingCount { get; set; }
    public int ApprovedCount { get; set; }
    public List<LowStockRow> LowStock { get; set; } = new();
    public List<ExpiringRow> Expiring { get; set; } = new();
    public List<RecentTransRow> Recent { get; set; } = new();
    public List<DailyMoveRow> Daily { get; set; } = new();
    public List<TopProductRow> TopIssued { get; set; } = new();
    public List<TaskRow> Tasks { get; set; } = new();
    public int TaskTotal { get; set; }
    public int TodayDocs { get; set; }
    public int InTransitCount { get; set; }
}

public record DailyMoveRow(DateTime Date, decimal In, decimal Out);

public record TopProductRow(int ProductId, string Sku, string Name, string UnitName, decimal Qty);

public record TaskRow(string Controller, long Id, string No, string Kind, string Step, string Where, DateTime Date, string Icon, bool NeedsApproval);

// ---------------- Chuyển kho ----------------

public class TransferFormVm
{
    public long Id { get; set; }
    public string? TransferNo { get; set; }
    public string? RejectReason { get; set; }

    [Display(Name = "Ngày chuyển")]
    public DateTime TransferDate { get; set; } = DateTime.Today;

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn kho đi")]
    [Display(Name = "Kho đi")]
    public int FromWarehouseId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn kho đến")]
    [Display(Name = "Kho đến")]
    public int ToWarehouseId { get; set; }

    [MaxLength(500)]
    [Display(Name = "Ghi chú")]
    public string? Note { get; set; }

    public List<TransferLineVm> Lines { get; set; } = new();
}

public class TransferLineVm
{
    public int ProductId { get; set; }
    public int? UnitId { get; set; }
    public int? FromLocationId { get; set; }
    public int? ToLocationId { get; set; }
    public decimal Qty { get; set; }
}

// ---------------- Kiểm kê ----------------

public class CountCreateVm
{
    [Display(Name = "Ngày kiểm kê")]
    public DateTime CountDate { get; set; } = DateTime.Today;

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn kho")]
    [Display(Name = "Kho")]
    public int WarehouseId { get; set; }

    [Display(Name = "Vị trí (để trống = toàn kho)")]
    public int? LocationId { get; set; }

    [Display(Name = "Nhóm hàng (để trống = mọi nhóm)")]
    public int? CategoryId { get; set; }

    [MaxLength(500)]
    [Display(Name = "Ghi chú")]
    public string? Note { get; set; }
}

public class CountAddLineVm
{
    public long CountId { get; set; }
    public int ProductId { get; set; }
    public int? LocationId { get; set; }
    public string? LotNo { get; set; }
    public DateTime? ExpDate { get; set; }
    public decimal CountedQty { get; set; }
}

// ---------------- Thanh tiến trình trạng thái phiếu ----------------

/// <summary>Các bước của vòng đời phiếu. Current = số bước đã xong (bằng Steps.Length khi hoàn tất).</summary>
public record DocStepsVm(string[] Steps, int Current, bool Cancelled)
{
    public static DocStepsVm For(DocStatus s) => new(
        ["Nháp", "Chờ duyệt", "Đã duyệt", "Đã ghi sổ"],
        s switch { DocStatus.Pending => 1, DocStatus.Approved => 2, DocStatus.Posted => 4, _ => 0 },
        s == DocStatus.Cancelled);

    public static DocStepsVm ForTransfer(DocStatus s, bool internalMove) => internalMove
        ? new(["Nháp", "Chờ duyệt", "Đã duyệt", "Đã chuyển vị trí"],
            s switch { DocStatus.Pending => 1, DocStatus.Approved => 2, DocStatus.InTransit or DocStatus.Posted => 4, _ => 0 },
            s == DocStatus.Cancelled)
        : new(["Nháp", "Chờ duyệt", "Đã duyệt", "Đang vận chuyển", "Kho đến đã nhận"],
            s switch { DocStatus.Pending => 1, DocStatus.Approved => 2, DocStatus.InTransit => 3, DocStatus.Posted => 5, _ => 0 },
            s == DocStatus.Cancelled);

    public static DocStepsVm ForCount(CountStatus s) => new(
        ["Mở đợt, chốt sổ", "Đang đếm", "Chờ duyệt", "Đã điều chỉnh"],
        s switch { CountStatus.Counting => 1, CountStatus.Pending => 2, CountStatus.Completed => 4, _ => 1 },
        s == CountStatus.Cancelled);
}
