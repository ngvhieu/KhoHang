using KhoHang.Web.Data;
using KhoHang.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Services;

/// <summary>
/// Cấp số phiếu dạng PN-2611-0001 (tiền tố - năm tháng - số thứ tự).
/// Phải gọi bên trong một transaction để khóa bộ đếm cho tới khi lưu xong phiếu.
/// </summary>
public class DocumentNumberService(AppDbContext db)
{
    public async Task<string> NextAsync(string prefix, DateTime date)
    {
        var key = $"{prefix}-{date:yyMM}";
        var seq = await db.DocumentSequences
            .FromSqlInterpolated($"SELECT * FROM dbo.DocumentSequences WITH (UPDLOCK, HOLDLOCK) WHERE [Key] = {key}")
            .FirstOrDefaultAsync();

        if (seq == null)
        {
            seq = new DocumentSequence { Key = key, LastNumber = 0 };
            db.DocumentSequences.Add(seq);
        }

        seq.LastNumber++;
        return $"{key}-{seq.LastNumber:D4}";
    }
}
