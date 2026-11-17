namespace KhoHang.Web.Infrastructure;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Storekeeper = "Storekeeper";
    public const string Accountant = "Accountant";

    /// <summary>Sửa danh mục hàng hóa, kho.</summary>
    public const string CatalogEditors = Admin + "," + Manager;

    /// <summary>Sửa nhà cung cấp, khách hàng.</summary>
    public const string PartnerEditors = Admin + "," + Manager + "," + Storekeeper;

    /// <summary>Lập, sửa, gửi duyệt, ghi sổ phiếu.</summary>
    public const string DocEditors = Admin + "," + Manager + "," + Storekeeper;

    /// <summary>Duyệt, từ chối, hủy phiếu.</summary>
    public const string Approvers = Admin + "," + Manager;

    /// <summary>Xem giá vốn, giá trị tồn.</summary>
    public const string CostViewers = Admin + "," + Manager + "," + Accountant;

    /// <summary>Khóa sổ cuối tháng.</summary>
    public const string PeriodClosers = Admin + "," + Accountant;

    public static readonly string[] All = [Admin, Manager, Storekeeper, Accountant];

    public static string DisplayName(string role) => role switch
    {
        Admin => "Quản trị hệ thống",
        Manager => "Quản lý kho",
        Storekeeper => "Thủ kho",
        Accountant => "Kế toán kho",
        _ => role
    };
}
