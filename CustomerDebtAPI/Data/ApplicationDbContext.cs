using Microsoft.EntityFrameworkCore;
using CustomerDebtAPI.Models;
using CustomerDebtAPI.Services;

namespace CustomerDebtAPI.Data
{
    public class ApplicationDbContext : DbContext
    {
        private readonly ICurrentStore _currentStore;

        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ICurrentStore currentStore)
            : base(options)
        {
            _currentStore = currentStore;
        }

        // The store of the logged-in user. Used by the filters below.
        private int? CurrentStoreId => _currentStore.StoreId;

        public DbSet<Store> Stores { get; set; }

        public DbSet<Customer> Customers { get; set; }

        public DbSet<Debt> Debts { get; set; }

        public DbSet<User> Users { get; set; }

        public DbSet<Product> Products { get; set; }

        public DbSet<Category> Categories { get; set; }

        public DbSet<Sale> Sales { get; set; }

        public DbSet<SaleItem> SaleItems { get; set; }

        public DbSet<DebtItem> DebtItems { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Every query only sees the rows of the logged-in user's store.
            // With no store (not logged in, or the Superadmin) no store data is returned.
            modelBuilder.Entity<Product>().HasQueryFilter(e => CurrentStoreId != null && e.StoreId == CurrentStoreId);
            modelBuilder.Entity<Category>().HasQueryFilter(e => CurrentStoreId != null && e.StoreId == CurrentStoreId);
            modelBuilder.Entity<Customer>().HasQueryFilter(e => CurrentStoreId != null && e.StoreId == CurrentStoreId);
            modelBuilder.Entity<Debt>().HasQueryFilter(e => CurrentStoreId != null && e.StoreId == CurrentStoreId);
            modelBuilder.Entity<DebtItem>().HasQueryFilter(e => CurrentStoreId != null && e.StoreId == CurrentStoreId);
            modelBuilder.Entity<Sale>().HasQueryFilter(e => CurrentStoreId != null && e.StoreId == CurrentStoreId);
            modelBuilder.Entity<SaleItem>().HasQueryFilter(e => CurrentStoreId != null && e.StoreId == CurrentStoreId);
            modelBuilder.Entity<User>().HasQueryFilter(e => CurrentStoreId != null && e.StoreId == CurrentStoreId);

            // Every store-owned table points to its store (a store with data cannot be deleted)
            modelBuilder.Entity<Product>().HasOne<Store>().WithMany().HasForeignKey(e => e.StoreId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Category>().HasOne<Store>().WithMany().HasForeignKey(e => e.StoreId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Customer>().HasOne<Store>().WithMany().HasForeignKey(e => e.StoreId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Debt>().HasOne<Store>().WithMany().HasForeignKey(e => e.StoreId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<DebtItem>().HasOne<Store>().WithMany().HasForeignKey(e => e.StoreId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Sale>().HasOne<Store>().WithMany().HasForeignKey(e => e.StoreId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<SaleItem>().HasOne<Store>().WithMany().HasForeignKey(e => e.StoreId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<User>().HasOne<Store>().WithMany().HasForeignKey(e => e.StoreId).OnDelete(DeleteBehavior.Restrict);
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            ApplyStore();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            ApplyStore();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        // New rows always get the store of the logged-in user (even if the request tried to
        // send another one), and the store of an existing row can never be changed.
        private void ApplyStore()
        {
            foreach (var entry in ChangeTracker.Entries<IStoreOwned>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (CurrentStoreId != null)
                        entry.Entity.StoreId = CurrentStoreId.Value;
                    else if (entry.Entity.StoreId == 0)
                        throw new InvalidOperationException("No store is selected for this request.");
                }
                else if (entry.State == EntityState.Modified)
                {
                    entry.Property(nameof(IStoreOwned.StoreId)).IsModified = false;
                }
            }
        }
    }
}
