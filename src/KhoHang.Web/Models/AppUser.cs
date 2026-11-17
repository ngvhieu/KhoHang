using System.ComponentModel.DataAnnotations;

namespace KhoHang.Web.Models;

public class AppUser
{
    public int Id { get; set; }

    [MaxLength(50)]
    public string UserName { get; set; } = "";

    [MaxLength(100)]
    public string FullName { get; set; } = "";

    [MaxLength(200)]
    public string? Email { get; set; }

    [MaxLength(500)]
    public string PasswordHash { get; set; } = "";

    /// <summary>Một trong các hằng số trong <see cref="Infrastructure.Roles"/>.</summary>
    [MaxLength(30)]
    public string Role { get; set; } = "";

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Kho được giao cho người dùng. Người dùng không được giao kho nào thì thao tác được mọi kho.</summary>
public class UserWarehouse
{
    public int UserId { get; set; }
    public AppUser? User { get; set; }

    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
}
