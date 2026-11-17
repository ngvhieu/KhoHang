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
