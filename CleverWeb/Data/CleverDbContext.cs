using CleverWeb.Infrastructure.Tenant;
using CleverWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace CleverWeb.Data
{
    public class CleverDbContext : DbContext
    {
        private readonly ITenantAccessor _tenantAccessor;

        public CleverDbContext(DbContextOptions<CleverDbContext> options, ITenantAccessor tenantAccessor) : base(options)
        {
            _tenantAccessor = tenantAccessor;
        }

        public DbSet<Tenant> Tenant { get; set; } = null!;
        public DbSet<Usuario> Usuario { get; set; } = null!;
        public DbSet<Membro> Membro { get; set; } = null!;
        public DbSet<Contribuicao> Contribuicao { get; set; } = null!;
        public DbSet<Despesa> Despesa { get; set; } = null!;
        public DbSet<RecorrenciaDespesa> RecorrenciaDespesa { get; set; } = null!;
        public DbSet<Fornecedor> Fornecedor { get; set; } = null!;
        public DbSet<Caixa> Caixa { get; set; } = null!;

        public IQueryable<Despesa> DespesasPagas => Despesa.Where(d => d.DataPagamento != null && d.MotivoExclusao == null);

        private int? CurrentTenantId => _tenantAccessor.CurrentTenantId;
        private const string TenantIdProperty = nameof(Models.Membro.TenantId);

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            ApplyTenantToEntities();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            ApplyTenantToEntities();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Tenant>(b =>
            {
                b.HasKey(x => x.Id);
                b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
                b.Property(x => x.Slug).HasMaxLength(100).IsRequired();
                b.HasIndex(x => x.Slug).IsUnique();
            });

            modelBuilder.Entity<Usuario>(b =>
            {
                b.HasKey(x => x.Id);
                b.HasOne(x => x.Tenant)
                 .WithMany(x => x.Usuarios)
                 .HasForeignKey(x => x.TenantId)
                 .OnDelete(DeleteBehavior.Restrict);
                b.HasOne(x => x.Membro)
                 .WithMany(x => x.Usuarios)
                 .HasForeignKey(x => x.MembroId)
                 .OnDelete(DeleteBehavior.Restrict);
                b.HasIndex(x => x.UserName).IsUnique();
            });

            modelBuilder.Entity<Membro>(b =>
            {
                b.HasKey(x => x.Id);
                b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
                b.Property(x => x.Email).HasMaxLength(200);
                b.Property(x => x.Telefone).HasMaxLength(50);
                b.HasOne(x => x.Tenant)
                 .WithMany(x => x.Membros)
                 .HasForeignKey(x => x.TenantId)
                 .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Contribuicao>(b =>
            {
                b.HasIndex(c => new { c.TenantId, c.SolicitacaoId }).IsUnique();
                b.HasOne(c => c.Membro)
                 .WithMany(m => m.Contribuicoes)
                 .HasForeignKey(c => c.MembroId)
                 .OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Tenant)
                 .WithMany(t => t.Contribuicoes)
                 .HasForeignKey(c => c.TenantId)
                 .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Despesa>(b =>
            {
                b.HasIndex(c => new { c.TenantId, c.SolicitacaoId }).IsUnique();
                b.HasOne(c => c.Recorrencia).WithMany().HasForeignKey(c => c.RecorrenciaId)
                    .OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Fornecedor)
                 .WithMany(m => m.Despesas)
                 .HasForeignKey(c => c.FornecedorId)
                 .OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Tenant)
                 .WithMany(t => t.Despesas)
                 .HasForeignKey(c => c.TenantId)
                 .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<RecorrenciaDespesa>(b =>
            {
                b.HasIndex(r => new { r.TenantId, r.ProximoVencimento });
                b.HasOne(r => r.Tenant).WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.Fornecedor).WithMany().HasForeignKey(r => r.FornecedorId).OnDelete(DeleteBehavior.Restrict);
                b.HasQueryFilter(r => r.TenantId == CurrentTenantId);
            });

            modelBuilder.Entity<Fornecedor>(b =>
            {
                b.HasOne(x => x.Tenant)
                 .WithMany(x => x.Fornecedores)
                 .HasForeignKey(x => x.TenantId)
                 .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Caixa>(b =>
            {
                b.HasOne(x => x.Tenant)
                 .WithMany(x => x.Caixas)
                 .HasForeignKey(x => x.TenantId)
                 .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Usuario>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
            modelBuilder.Entity<Membro>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
            modelBuilder.Entity<Contribuicao>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
            modelBuilder.Entity<Despesa>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
            modelBuilder.Entity<Fornecedor>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
            modelBuilder.Entity<Caixa>().HasQueryFilter(x => x.TenantId == CurrentTenantId);

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                var tenantProperty = entityType.FindProperty(TenantIdProperty);
                if (tenantProperty != null)
                    tenantProperty.IsConcurrencyToken = true;
            }
        }

        private void ApplyTenantToEntities()
        {
            foreach (var entry in ChangeTracker.Entries())
            {
                if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)
                    || entry.Metadata.FindProperty(TenantIdProperty) == null)
                    continue;

                var tenantId = CurrentTenantId;
                if (tenantId is not > 0)
                    throw new InvalidOperationException("Selecione uma igreja antes de gravar um registro.");

                var tenantProperty = entry.Property(TenantIdProperty);
                var isNew = entry.State == EntityState.Added;
                if (isNew && (int)tenantProperty.CurrentValue! == 0)
                    tenantProperty.CurrentValue = tenantId.Value;

                var canManageOtherChurches = _tenantAccessor.IsGlobalAdmin
                    && (entry.Entity is Usuario || (isNew && entry.Entity is Membro));
                if (!canManageOtherChurches && ((int)tenantProperty.CurrentValue! != tenantId
                    || (!isNew && (int)tenantProperty.OriginalValue! != tenantId)))
                    throw new InvalidOperationException("O registro não pertence à igreja atual.");
            }
        }
    }
}
