using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using ReUseUiTM.Core;
namespace ReUseUiTM.Infrastructure;
public sealed class ReUseDbContext(DbContextOptions<ReUseDbContext> options) : DbContext(options), IDataProtectionKeyContext {
 public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;
 public DbSet<ItemListing> Listings => Set<ItemListing>();
 public DbSet<StoredListingPhoto> StoredListingPhotos => Set<StoredListingPhoto>();
 public DbSet<StudentAccount> Accounts => Set<StudentAccount>();
 public DbSet<AccountModeration> AccountModerationEvents => Set<AccountModeration>();
 public DbSet<SharingRequest> SharingRequests => Set<SharingRequest>();
 public DbSet<RequestAuditEntry> RequestAuditEntries => Set<RequestAuditEntry>();
 public DbSet<ListingReport> ListingReports => Set<ListingReport>();
 protected override void OnModelCreating(ModelBuilder b) {
  b.Entity<StoredListingPhoto>().Property(photo => photo.Content).HasColumnType("longblob");
  b.Entity<ItemListing>().Property(x => x.Title).IsConcurrencyToken();
  b.Entity<ItemListing>().Property(x => x.Category).IsConcurrencyToken();
  b.Entity<ItemListing>().Property(x => x.EmbeddingModel).HasMaxLength(100);
  b.Entity<ItemListing>().Property(x => x.EmbeddingJson).HasColumnType("json");
  b.Entity<RequestAuditEntry>().Property(x => x.Status).HasMaxLength(20);
  b.Entity<ItemListing>().Property(x => x.EstimatedValueRm).HasPrecision(10, 2);
  b.Entity<SharingRequest>().Property(x => x.EstimatedSavingsRm).HasPrecision(10, 2);
  b.Entity<StudentAccount>().Property(x => x.SessionVersion).IsConcurrencyToken();
  b.Entity<ListingReport>().Property(x => x.Status).HasMaxLength(16).IsConcurrencyToken();
  b.Entity<ListingReport>().Property(x => x.Reason).HasMaxLength(500);
  b.Entity<ListingReport>().HasIndex(x => new { x.ListingId, x.ReporterId }).IsUnique();
  b.Entity<SharingRequest>().Property(x => x.Status).IsConcurrencyToken();
  b.Entity<SharingRequest>().Property(x => x.OwnerHandoverAtUtc).IsConcurrencyToken();
  b.Entity<SharingRequest>().Property(x => x.RequesterHandoverAtUtc).IsConcurrencyToken();
  b.Entity<SharingRequest>().Property(x => x.Rating).IsConcurrencyToken();
  b.Entity<SharingRequest>().Property(x => x.OwnerRating).IsConcurrencyToken();
  b.Entity<SharingRequest>().HasIndex(x => new { x.ListingId, x.RequesterId }).IsUnique();
  b.Entity<ItemListing>().Property(x => x.IsAvailable).IsConcurrencyToken();
  b.Entity<ItemListing>().Property(x => x.ImageUrl).IsConcurrencyToken();
  b.Entity<StudentAccount>().Property(x => x.Email).HasMaxLength(254);
  b.Entity<StudentAccount>().HasIndex(x => x.Email).IsUnique();
  var e=b.Entity<ItemListing>();e.Property(x=>x.Title).HasMaxLength(150);e.Property(x=>x.Description).HasMaxLength(2000);
  e.HasQueryFilter(listing => !listing.IsWithdrawn &&
      !ListingReports.Any(report => report.ListingId == listing.Id && report.Status == "Hidden"));
  if (!Database.IsInMemory()) return;
  e.HasData(
  new ItemListing{Id=1,Title="Engineering Mathematics Textbooks",Description="A useful set of engineering mathematics books.",Category="Textbooks",Condition="Good condition",SharingType="Borrow",OwnerName="Aina M.",Campus="Shah Alam",ImageUrl="/assets/textbooks.png"},
  new ItemListing{Id=2,Title="Scientific Calculator",Description="Scientific calculator in like-new condition.",Category="Calculators",Condition="Like new condition",SharingType="Donate",OwnerName="Hakim R.",Campus="Shah Alam",ImageUrl="/assets/calculator.png"},
  new ItemListing{Id=3,Title="Chemistry Lab Glassware Set",Description="Chemistry lab equipment set.",Category="Lab Equipment",Condition="Good condition",SharingType="Exchange",OwnerName="Farah N.",Campus="Puncak Alam",ImageUrl="/assets/calculator.png",IsAvailable=false},
  new ItemListing{Id=4,Title="Academic Graduation Gown",Description="Graduation gown available to borrow.",Category="Academic Attire",Condition="Excellent condition",SharingType="Borrow",OwnerName="Daniel L.",Campus="Puncak Perdana",ImageUrl="/assets/graduation-gown.png"}); }
}
