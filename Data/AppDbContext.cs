using Microsoft.EntityFrameworkCore;
using WebApplication.Models;
using WebApplication.Models.DbGenerated;

namespace WebApplication.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options)
            : base(options)
        {
        }

        public DbSet<Teacher> Teachers { get; set; }
        public DbSet<Group> Groups { get; set; }
        public DbSet<Discipline> Disciplines { get; set; }

        public DbSet<TeacherAvailability> TeacherAvailabilities { get; set; }

        // 🔥 ДОБАВИЛИ КАФЕДРЫ
        public DbSet<Department> Departments { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // 🔥 ЯВНО УКАЗЫВАЕМ ТАБЛИЦУ (ВАЖНО ИЗ-ЗА РЕГИСТРА)
            modelBuilder.Entity<Department>().ToTable("Departments");

            // (опционально, но рекомендую — чтобы не было сюрпризов)
            modelBuilder.Entity<Teacher>().ToTable("teachers");
            modelBuilder.Entity<Group>().ToTable("groups");
            modelBuilder.Entity<Discipline>().ToTable("disciplines");
            modelBuilder.Entity<TeacherAvailability>().ToTable("TeacherAvailability");
        }
    }
}