using KhoHang.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductUnit> ProductUnits => Set<ProductUnit>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Lot> Lots => Set<Lot>();
    public DbSet<InventoryItem> Inventory => Set<InventoryItem>();
    public DbSet<InventoryTransaction> InventoryTransactions => Set<InventoryTransaction>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
    public DbSet<GoodsIssue> GoodsIssues => Set<GoodsIssue>();
    public DbSet<GoodsIssueLine> GoodsIssueLines => Set<GoodsIssueLine>();
    public DbSet<GoodsIssueAllocation> GoodsIssueAllocations => Set<GoodsIssueAllocation>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();
    public DbSet<StockTransferAllocation> StockTransferAllocations => Set<StockTransferAllocation>();
    public DbSet<StockCount> StockCounts => Set<StockCount>();
    public DbSet<StockCountLine> StockCountLines => Set<StockCountLine>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<StockAdjustmentLine> StockAdjustmentLines => Set<StockAdjustmentLine>();
    public DbSet<UserWarehouse> UserWarehouses => Set<UserWarehouse>();
    public DbSet<ClosedPeriod> ClosedPeriods => Set<ClosedPeriod>();
    public DbSet<PeriodBalance> PeriodBalances => Set<PeriodBalance>();
    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Số lượng và đơn giá: DECIMAL(18,4)
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
    }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        // Áp dụng khi EF tạo database mới
        mb.UseCollation("Vietnamese_CI_AS");

        mb.Entity<AppUser>().HasIndex(x => x.UserName).IsUnique();
        mb.Entity<Unit>().HasIndex(x => x.Code).IsUnique();
        mb.Entity<Category>().HasOne(x => x.Parent).WithMany().HasForeignKey(x => x.ParentId);

        mb.Entity<Product>(e =>
        {
            e.HasIndex(x => x.Sku).IsUnique();
            e.HasIndex(x => x.Barcode).IsUnique().HasFilter("[Barcode] IS NOT NULL");
            e.HasIndex(x => x.Name);
        });

        mb.Entity<ProductUnit>(e =>
        {
            e.HasIndex(x => new { x.ProductId, x.UnitId }).IsUnique();
            e.HasIndex(x => x.Barcode).IsUnique().HasFilter("[Barcode] IS NOT NULL");
            e.Property(x => x.ConversionRate).HasPrecision(18, 6);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId);
        });
        mb.Entity<GoodsReceiptLine>().Property(x => x.ConversionRate).HasPrecision(18, 6).HasDefaultValue(1m);
        mb.Entity<GoodsIssueLine>().Property(x => x.ConversionRate).HasPrecision(18, 6).HasDefaultValue(1m);
        mb.Entity<StockTransferLine>().Property(x => x.ConversionRate).HasPrecision(18, 6).HasDefaultValue(1m);

        mb.Entity<Warehouse>().HasIndex(x => x.Code).IsUnique();
        mb.Entity<Location>().HasIndex(x => new { x.WarehouseId, x.Code }).IsUnique();
        mb.Entity<Supplier>().HasIndex(x => x.Code).IsUnique();
        mb.Entity<Customer>().HasIndex(x => x.Code).IsUnique();

        mb.Entity<Lot>(e =>
        {
            e.HasIndex(x => new { x.ProductId, x.LotNo }).IsUnique();
            e.Property(x => x.ExpDate).HasColumnType("date");
        });

        mb.Entity<InventoryItem>(e =>
        {
            e.ToTable("Inventory", t => t.HasCheckConstraint(
                "CK_Inventory_Qty",
                "[QtyOnHand] >= 0 AND [QtyReserved] >= 0 AND [QtyReserved] <= [QtyOnHand]"));
            // HasFilter(null): SQL Server coi các NULL là bằng nhau => mỗi tổ hợp kho–hàng–vị trí–lô chỉ có 1 dòng
            e.HasIndex(x => new { x.WarehouseId, x.ProductId, x.LocationId, x.LotId }).IsUnique().HasFilter(null);
            e.HasIndex(x => x.ProductId);
        });

        mb.Entity<InventoryTransaction>(e =>
        {
            e.Property(x => x.TransDate).HasColumnType("date");
            e.HasIndex(x => new { x.ProductId, x.WarehouseId, x.TransDate });
            e.HasIndex(x => new { x.RefType, x.RefId });
        });

        mb.Entity<GoodsReceipt>(e =>
        {
            e.HasIndex(x => x.ReceiptNo).IsUnique();
            e.HasIndex(x => new { x.WarehouseId, x.ReceiptDate, x.Status });
            e.Property(x => x.ReceiptDate).HasColumnType("date");
            e.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedById);
            e.HasOne(x => x.ApprovedByUser).WithMany().HasForeignKey(x => x.ApprovedById);
        });
        mb.Entity<GoodsReceiptLine>().Property(x => x.ExpDate).HasColumnType("date");

        mb.Entity<GoodsIssue>(e =>
        {
            e.HasIndex(x => x.IssueNo).IsUnique();
            e.HasIndex(x => new { x.WarehouseId, x.IssueDate, x.Status });
            e.Property(x => x.IssueDate).HasColumnType("date");
            e.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedById);
            e.HasOne(x => x.ApprovedByUser).WithMany().HasForeignKey(x => x.ApprovedById);
        });

        mb.Entity<StockTransfer>(e =>
        {
            e.HasIndex(x => x.TransferNo).IsUnique();
            e.HasIndex(x => new { x.FromWarehouseId, x.TransferDate, x.Status });
            e.HasIndex(x => new { x.ToWarehouseId, x.Status });
            e.Property(x => x.TransferDate).HasColumnType("date");
            e.HasOne(x => x.FromWarehouse).WithMany().HasForeignKey(x => x.FromWarehouseId);
            e.HasOne(x => x.ToWarehouse).WithMany().HasForeignKey(x => x.ToWarehouseId);
            e.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedById);
            e.HasOne(x => x.ApprovedByUser).WithMany().HasForeignKey(x => x.ApprovedById);
            e.HasOne(x => x.ShippedByUser).WithMany().HasForeignKey(x => x.ShippedById);
            e.HasOne(x => x.ReceivedByUser).WithMany().HasForeignKey(x => x.ReceivedById);
            e.Ignore(x => x.IsInternalMove);
        });
        mb.Entity<StockTransferLine>(e =>
        {
            e.HasOne(x => x.FromLocation).WithMany().HasForeignKey(x => x.FromLocationId);
            e.HasOne(x => x.ToLocation).WithMany().HasForeignKey(x => x.ToLocationId);
        });

        mb.Entity<StockCount>(e =>
        {
            e.HasIndex(x => x.CountNo).IsUnique();
            e.HasIndex(x => new { x.WarehouseId, x.Status });
            e.Property(x => x.CountDate).HasColumnType("date");
            e.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedById);
            e.HasOne(x => x.SubmittedByUser).WithMany().HasForeignKey(x => x.SubmittedById);
            e.HasOne(x => x.ApprovedByUser).WithMany().HasForeignKey(x => x.ApprovedById);
            e.HasOne(x => x.Adjustment).WithMany().HasForeignKey(x => x.AdjustmentId);
            e.Ignore(x => x.IsOpen);
        });
        mb.Entity<StockCountLine>(e =>
        {
            e.Ignore(x => x.DiffQty);
            e.HasIndex(x => new { x.CountId, x.ProductId, x.LocationId, x.LotId }).IsUnique().HasFilter(null);
        });

        mb.Entity<StockAdjustment>(e =>
        {
            e.HasIndex(x => x.AdjustmentNo).IsUnique();
            e.Property(x => x.AdjustmentDate).HasColumnType("date");
            e.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedById);
        });

        mb.Entity<UserWarehouse>().HasKey(x => new { x.UserId, x.WarehouseId });

        mb.Entity<ClosedPeriod>(e =>
        {
            e.HasIndex(x => x.PeriodStart).IsUnique();
            e.Property(x => x.PeriodStart).HasColumnType("date");
            e.Property(x => x.PeriodEnd).HasColumnType("date");
            e.HasOne(x => x.ClosedByUser).WithMany().HasForeignKey(x => x.ClosedById);
        });
        mb.Entity<PeriodBalance>(e =>
        {
            e.Property(x => x.PeriodEnd).HasColumnType("date");
            e.Property(x => x.Value).HasPrecision(18, 2);
            e.HasIndex(x => new { x.PeriodEnd, x.WarehouseId, x.ProductId }).IsUnique();
        });

        mb.Entity<DocumentSequence>().HasKey(x => x.Key);

        // Mặc định không xóa dây chuyền (tránh lỗi "multiple cascade paths" của SQL Server)
        foreach (var fk in mb.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()))
        {
            fk.DeleteBehavior = DeleteBehavior.Restrict;
        }

        // Riêng dòng phiếu thì xóa theo đầu phiếu (chỉ xóa được phiếu Nháp)
        mb.Entity<GoodsReceiptLine>().HasOne(x => x.Receipt).WithMany(x => x.Lines)
            .HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<GoodsIssueLine>().HasOne(x => x.Issue).WithMany(x => x.Lines)
            .HasForeignKey(x => x.IssueId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<GoodsIssueAllocation>().HasOne(x => x.IssueLine).WithMany(x => x.Allocations)
            .HasForeignKey(x => x.IssueLineId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<StockTransferLine>().HasOne(x => x.Transfer).WithMany(x => x.Lines)
            .HasForeignKey(x => x.TransferId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<StockTransferAllocation>().HasOne(x => x.TransferLine).WithMany(x => x.Allocations)
            .HasForeignKey(x => x.TransferLineId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<StockCountLine>().HasOne(x => x.Count).WithMany(x => x.Lines)
            .HasForeignKey(x => x.CountId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<StockAdjustmentLine>().HasOne(x => x.Adjustment).WithMany(x => x.Lines)
            .HasForeignKey(x => x.AdjustmentId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<UserWarehouse>().HasOne(x => x.User).WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        mb.Entity<ProductUnit>().HasOne(x => x.Product).WithMany()
            .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}
