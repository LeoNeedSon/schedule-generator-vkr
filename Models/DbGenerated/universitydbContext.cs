using Microsoft.EntityFrameworkCore;
using WebApplication.Models;

namespace WebApplication.Models.DbGenerated
{
    public partial class universitydbContext : DbContext
    {
        public universitydbContext()
        {
        }

        public universitydbContext(DbContextOptions<universitydbContext> options)
            : base(options)
        {
        }

        public virtual DbSet<Auditorium> Auditoria { get; set; }
        public virtual DbSet<Department> Departments { get; set; }
        public virtual DbSet<Discipline> Disciplines { get; set; }
        public virtual DbSet<DisciplineTeacherGroup> DisciplineTeacherGroups { get; set; }
        public virtual DbSet<Group> Groups { get; set; }
        public virtual DbSet<Teacher> Teachers { get; set; }
        public virtual DbSet<TeacherAvailability> TeacherAvailabilities { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                optionsBuilder.UseNpgsql("Host=localhost;Port=5432;Database=universitydb;Username=postgres;Password=12345678");
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.HasAnnotation("Relational:Collation", "Russian_Russia.1251");

            modelBuilder.Entity<Auditorium>(entity =>
            {
                entity.ToTable("auditorium"); // 🔹 исправлено на единственное число
                entity.Property(e => e.Name).IsRequired().HasColumnType("char");
            });

            modelBuilder.Entity<Department>(entity =>
            {
                entity.ToTable("departments");
                entity.Property(e => e.Name).IsRequired().HasColumnType("char");
            });

            modelBuilder.Entity<Discipline>(entity =>
            {
                entity.ToTable("disciplines"); // 🔹 оставляем как есть
                entity.Property(e => e.Name).IsRequired().HasColumnType("char");
            });

            modelBuilder.Entity<DisciplineTeacherGroup>(entity =>
            {
                entity.ToTable("disciplineteachergroup"); // 🔹 исправлено на одно слово

                entity.HasOne(d => d.Auditorium)
                    .WithMany(p => p.DisciplineTeacherGroups)
                    .HasForeignKey(d => d.AuditoriumId)
                    .OnDelete(DeleteBehavior.ClientSetNull);

                entity.HasOne(d => d.Discipline)
                    .WithMany(p => p.DisciplineTeacherGroups)
                    .HasForeignKey(d => d.DisciplineId)
                    .OnDelete(DeleteBehavior.ClientSetNull);

                entity.HasOne(d => d.Group)
                    .WithMany(p => p.DisciplineTeacherGroups)
                    .HasForeignKey(d => d.GroupId)
                    .OnDelete(DeleteBehavior.ClientSetNull);

                entity.HasOne(d => d.Teacher)
                    .WithMany(p => p.DisciplineTeacherGroups)
                    .HasForeignKey(d => d.TeacherId)
                    .OnDelete(DeleteBehavior.ClientSetNull);
            });

            modelBuilder.Entity<Group>(entity =>
            {
                entity.ToTable("groups"); // 🔹 оставляем как есть
                entity.Property(e => e.Name).IsRequired().HasColumnType("char");

                entity.HasOne(d => d.Department)
                    .WithMany(p => p.Groups)
                    .HasForeignKey(d => d.DepartmentId)
                    .OnDelete(DeleteBehavior.ClientSetNull);
            });

            modelBuilder.Entity<Teacher>(entity =>
            {
                entity.ToTable("teachers");
                entity.Property(e => e.FullName).IsRequired().HasColumnType("char");

                entity.HasOne(d => d.Department)
                    .WithMany(p => p.Teachers)
                    .HasForeignKey(d => d.DepartmentId)
                    .OnDelete(DeleteBehavior.ClientSetNull);
            });

            modelBuilder.Entity<TeacherAvailability>(entity =>
            {
                entity.ToTable("teacheravailability");
            });

            OnModelCreatingPartial(modelBuilder);
        }

        partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
    }
}
