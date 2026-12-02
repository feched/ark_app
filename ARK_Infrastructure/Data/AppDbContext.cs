using System;
using System.Collections.Generic;
using System.Data;
using System.Text;
using ARK_Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ARK_Infrastructure.Data
{

    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<Role> Roles => Set<Role>();
        public DbSet<User> Users => Set<User>();
        public DbSet<Group> Groups => Set<Group>();
        public DbSet<Corpus> Corpus => Set<Corpus>();
        public DbSet<Course> Courses => Set<Course>();
        public DbSet<Specialization> Specializations => Set<Specialization>();
        public DbSet<Discipline> Disciplines => Set<Discipline>();
        public DbSet<Cabinet> Cabinets => Set<Cabinet>();
        public DbSet<TypeCabinet> TypeCabinets => Set<TypeCabinet>();



        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Маппинг таблицы roles
            modelBuilder.Entity<Role>(entity =>
            {
                entity.ToTable("roles");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_role");
                entity.Property(e => e.NameRole).HasColumnName("name_role");
                entity.Property(e => e.Description).HasColumnName("description");
            });

            // Маппинг таблицы users
            modelBuilder.Entity<User>(entity =>
            {
                entity.ToTable("users");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_users");
                entity.Property(e => e.RoleId).HasColumnName("id_role");
                entity.Property(e => e.LastName).HasColumnName("last_name");
                entity.Property(e => e.FirstName).HasColumnName("first_name");
                entity.Property(e => e.Patronymic).HasColumnName("patronymic");
                entity.Property(e => e.Email).HasColumnName("email");
                entity.Property(e => e.Login).HasColumnName("login").IsRequired();
                entity.Property(e => e.PasswordHash).HasColumnName("pass_hash");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");

                entity.HasOne(d => d.Role)
                      .WithMany(p => p.Users)
                      .HasForeignKey(d => d.RoleId);
            });

            // Маппинг таблицы group_
            modelBuilder.Entity<Group>(entity =>
            {
                entity.ToTable("group_");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_group");
                entity.Property(e => e.NumberGroup).HasColumnName("number_group");
                entity.Property(e => e.CorpusId).HasColumnName("corpus");
                entity.Property(e => e.SpecializationId).HasColumnName("specialization");
                entity.Property(e => e.CourseId).HasColumnName("course");
                entity.Property(e => e.YearAdmission).HasColumnName("year_admission");

                entity.HasOne(d => d.Corpus).WithMany().HasForeignKey(d => d.CorpusId);
                entity.HasOne(d => d.Specialization).WithMany().HasForeignKey(d => d.SpecializationId);
                entity.HasOne(d => d.Course).WithMany().HasForeignKey(d => d.CourseId);
            });

            // Маппинг таблицы corpus
            modelBuilder.Entity<Corpus>(entity => {
                entity.ToTable("corpus");
                entity.Property(e => e.Id).HasColumnName("id_corpus");
                entity.Property(e => e.NameCorpus).HasColumnName("name_corpus");
                entity.Property(e => e.Description).HasColumnName("description");
            });

            // Маппинг таблицы type_cabinet
            modelBuilder.Entity<TypeCabinet>(entity => {
                entity.ToTable("type_cabinet");
                entity.Property(e => e.Id).HasColumnName("id_type_cabinet");
                entity.Property(e => e.NameTypeCabinet).HasColumnName("name_type_cabinet");
            });

            // Маппинг таблицы course
            modelBuilder.Entity<Course>(entity => {
                entity.ToTable("course");
                entity.Property(e => e.Id).HasColumnName("id_course");
                entity.Property(e => e.NameCourse).HasColumnName("name_course");
            });

            // Маппинг таблицы specialization
            modelBuilder.Entity<Specialization>(entity => {
                entity.ToTable("specialization");
                entity.Property(e => e.Id).HasColumnName("id_specialization");
                entity.Property(e => e.CodeSpecialization).HasColumnName("code_specialization");
                entity.Property(e => e.NameSpecialization).HasColumnName("name_specialization");
            });

            // Маппинг таблицы discipline
            modelBuilder.Entity<Discipline>(entity =>
            {
                entity.ToTable("discipline");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_discipline");
                entity.Property(e => e.NameDiscipline).HasColumnName("name_discipline");
            });

            // Маппинг таблицы cabinet
            modelBuilder.Entity<Cabinet>(entity =>
            {
                entity.ToTable("cabinet");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_cabinet");
                entity.Property(e => e.NumCab).HasColumnName("num_cab");
                entity.Property(e => e.CorpusId).HasColumnName("corpus");
                entity.Property(e => e.TypeCabinetId).HasColumnName("type_cabinet");

                // Настройка связей
                entity.HasOne(d => d.Corpus)
                      .WithMany()
                      .HasForeignKey(d => d.CorpusId);

                entity.HasOne(d => d.TypeCabinet)
                      .WithMany()
                      .HasForeignKey(d => d.TypeCabinetId);
            });
        }

    }
}
