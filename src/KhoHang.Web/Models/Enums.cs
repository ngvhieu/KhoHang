using System.ComponentModel.DataAnnotations;

namespace KhoHang.Web.Models;

/// <summary>Trạng thái dùng chung cho mọi loại phiếu.</summary>
public enum DocStatus : byte
{
    [Display(Name = "Nháp")] Draft = 0,
    [Display(Name = "Chờ duyệt")] Pending = 1,
    [Display(Name = "Đã duyệt")] Approved = 2,
    [Display(Name = "Hoàn tất")] Posted = 3,
    /// <summary>Chỉ dùng cho phiếu chuyển kho: kho đi đã xuất, chờ kho đến nhận.</summary>
    [Display(Name = "Đang vận chuyển")] InTransit = 4,
    [Display(Name = "Đã hủy")] Cancelled = 9
}

public enum ReceiptType : byte
{
    [Display(Name = "Mua hàng")] Purchase = 1,
    [Display(Name = "Hàng bán bị trả lại")] SalesReturn = 2,
    [Display(Name = "Nhập khác")] Other = 3,
    [Display(Name = "Tồn đầu kỳ")] Opening = 4
}

public enum IssueType : byte
{
    [Display(Name = "Bán hàng")] Sale = 1,
    [Display(Name = "Trả nhà cung cấp")] ReturnToSupplier = 2,
    [Display(Name = "Xuất dùng nội bộ")] Internal = 3,
    [Display(Name = "Xuất hủy")] Disposal = 4
}

public enum TransType : byte
{
    [Display(Name = "Nhập kho")] Receipt = 1,
    [Display(Name = "Xuất kho")] Issue = 2,
    [Display(Name = "Chuyển đi")] TransferOut = 3,
    [Display(Name = "Chuyển đến")] TransferIn = 4,
    [Display(Name = "Điều chỉnh")] Adjustment = 5
}
