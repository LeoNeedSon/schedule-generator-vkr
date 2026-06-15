using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OfficeOpenXml;
using Microsoft.EntityFrameworkCore;
using WebApplication.Models.DbGenerated;
using WebApplication.Services;
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace WebApplication
{
    public class Startup
    {
        public Startup(IConfiguration configuration)
        {
            Configuration = configuration;
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        }

        public IConfiguration Configuration { get; }

        public void ConfigureServices(IServiceCollection services)
        {
            // 🔹 УВЕЛИЧИВАЕМ ЛИМИТЫ ДЛЯ БОЛЬШИХ ФОРМ
            services.Configure<FormOptions>(options =>
            {
                options.ValueCountLimit = 100000;
                options.ValueLengthLimit = int.MaxValue;
                options.MultipartBodyLengthLimit = long.MaxValue;
            });

            // 🔹 УВЕЛИЧИВАЕМ ЛИМИТ ЗАПРОСА ДЛЯ Kestrel
            services.Configure<KestrelServerOptions>(options =>
            {
                options.Limits.MaxRequestBodySize = null;
            });

            // 🔹 УВЕЛИЧИВАЕМ ЛИМИТ ЗАПРОСА ДЛЯ IIS
            services.Configure<IISServerOptions>(options =>
            {
                options.MaxRequestBodySize = null;
            });

            // 🔹 ОСНОВНЫЕ СЕРВИСЫ MVC
            services.AddControllersWithViews()
                    .AddNewtonsoftJson(options =>
                    {
                        options.SerializerSettings.ReferenceLoopHandling = Newtonsoft.Json.ReferenceLoopHandling.Ignore;
                    });

            // 🔹 РЕГИСТРАЦИЯ СЕРВИСОВ
            services.AddTransient<ScheduleGenerator>();

            var connStr = Configuration.GetConnectionString("PostgresConnection");
            if (string.IsNullOrEmpty(connStr))
            {
                // Railway provides DATABASE_URL in URI format (postgresql://user:pass@host:port/db)
                var databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
                if (!string.IsNullOrEmpty(databaseUrl))
                {
                    var uri = new Uri(databaseUrl);
                    var userInfo = uri.UserInfo.Split(':');
                    var user = userInfo[0];
                    var pass = userInfo.Length > 1 ? userInfo[1] : "";
                    connStr = $"Host={uri.Host};Port={uri.Port};Database={uri.AbsolutePath.TrimStart('/')};Username={user};Password={pass};Pooling=true;CommandTimeout=300;";
                }
            }
            if (string.IsNullOrEmpty(connStr))
            {
                // Fallback: build from Railway's individual PG env vars
                var pgHost = Environment.GetEnvironmentVariable("PGHOST") ?? "localhost";
                var pgPort = Environment.GetEnvironmentVariable("PGPORT") ?? "5432";
                var pgDb = Environment.GetEnvironmentVariable("PGDATABASE") ?? "universitydb";
                var pgUser = Environment.GetEnvironmentVariable("PGUSER") ?? "postgres";
                var pgPass = Environment.GetEnvironmentVariable("PGPASSWORD") ?? "";
                connStr = $"Host={pgHost};Port={pgPort};Database={pgDb};Username={pgUser};Password={pgPass};Pooling=true;CommandTimeout=300;";
            }
            services.AddDbContext<universitydbContext>(options =>
                options.UseNpgsql(connStr));

            // 🔹 СЕССИИ
            services.AddSession(options =>
            {
                options.IdleTimeout = TimeSpan.FromMinutes(30);
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.Name = "ScheduleApp";
            });

            // 🔹 ДОПОЛНИТЕЛЬНЫЕ СЕРВИСЫ
            services.AddHttpContextAccessor();
            services.AddMemoryCache();

            // 🔹 CORS (если нужно)
            services.AddCors(options =>
            {
                options.AddDefaultPolicy(builder =>
                {
                    builder.AllowAnyOrigin()
                           .AllowAnyMethod()
                           .AllowAnyHeader();
                });
            });
        }

        public void Configure(IApplicationBuilder app, IWebHostEnvironment env, ILogger<Startup> logger)
        {
            logger.LogInformation("🚀 Запуск приложения...");

            // Forwarded headers for reverse proxy (Railway, etc.)
            app.UseForwardedHeaders(new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
            });

            if (env.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
                logger.LogInformation("✅ Режим разработки активирован");
            }
            else
            {
                app.UseExceptionHandler("/Home/Error");
                app.UseHsts();
                logger.LogInformation("✅ Режим production активирован");
            }

            // HTTPS redirect only in development; behind reverse proxy (Railway) it's handled upstream
            if (env.IsDevelopment())
            {
                app.UseHttpsRedirection();
            }
            app.UseStaticFiles();
            app.UseRouting();

            // 🔹 CORS должен быть после Routing и до Authorization
            app.UseCors();

            app.UseSession();
            app.UseAuthorization();

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllerRoute(
                    name: "default",
                    pattern: "{controller=Home}/{action=Index}/{id?}");
            });

            // 🔹 ИНИЦИАЛИЗАЦИЯ БАЗЫ ДАННЫХ
            InitializeDatabase(app);

            logger.LogInformation("✅ Приложение успешно настроено");
        }

        private void InitializeDatabase(IApplicationBuilder app)
        {
            var serviceScopeFactory = app.ApplicationServices.GetRequiredService<IServiceScopeFactory>();

            using (var scope = serviceScopeFactory.CreateScope())
            {
                var services = scope.ServiceProvider;

                try
                {
                    var context = services.GetRequiredService<universitydbContext>();
                    var logger = services.GetRequiredService<ILogger<Startup>>();

                    if (context.Database.CanConnect())
                    {
                        logger.LogInformation("✅ База данных подключена успешно");

                        // 🔹 СОЗДАЁМ ТАБЛИЦЫ, ЕСЛИ ИХ НЕТ
                        context.Database.EnsureCreated();
                        logger.LogInformation("✅ Схема базы данных проверена/создана");

                        // 🔹 ДОБАВЛЯЕМ MISSING КОЛОНКИ (для случаев, когда БД создана старой версией кода)
                        try
                        {
                            using var alterCmd = context.Database.GetDbConnection().CreateCommand();
                            alterCmd.CommandText = "SELECT column_name FROM information_schema.columns WHERE table_name='disciplines' AND column_name='Semester'";
                            context.Database.OpenConnection();
                            var semesterColExists = alterCmd.ExecuteScalar() != null;
                            context.Database.CloseConnection();
                            if (!semesterColExists)
                            {
                                using var addCmd = context.Database.GetDbConnection().CreateCommand();
                                addCmd.CommandText = "ALTER TABLE disciplines ADD COLUMN \"Semester\" integer NOT NULL DEFAULT 1";
                                context.Database.OpenConnection();
                                addCmd.ExecuteNonQuery();
                                context.Database.CloseConnection();
                                logger.LogInformation("✅ Добавлена колонка Semester в таблицу disciplines");
                            }
                        }
                        catch (Exception exCol)
                        {
                            logger.LogWarning($"⚠️ Не удалось проверить/добавить колонку Semester: {exCol.Message}");
                        }

                        // 🔹 ПРОВЕРЯЕМ СТРУКТУРУ ТАБЛИЦ
                        try
                        {
                            using var cmd = context.Database.GetDbConnection().CreateCommand();
                            cmd.CommandText = "SELECT column_name FROM information_schema.columns WHERE table_name='disciplines' ORDER BY ordinal_position";
                            context.Database.OpenConnection();
                            var cols = new List<string>();
                            using var rdr = cmd.ExecuteReader();
                            while (rdr.Read()) cols.Add(rdr.GetString(0));
                            logger.LogInformation($"📊 Столбцы таблицы disciplines: {string.Join(", ", cols)}");
                        }
                        catch (Exception ex2)
                        {
                            logger.LogWarning($"⚠️ Не удалось проверить структуру: {ex2.Message}");
                        }

                        // 🔹 ЛОГИРУЕМ ТЕКУЩЕЕ СОСТОЯНИЕ БД
                        var teachersCount = context.Teachers.Count();
                        var groupsCount = context.Groups.Count();
                        var departmentsCount = context.Departments.Count();
                        var auditoriaCount = context.Auditoria.Count();

                        logger.LogInformation($"📊 Текущее состояние БД:");
                        logger.LogInformation($"• Преподавателей: {teachersCount}");
                        logger.LogInformation($"• Групп: {groupsCount}");
                        logger.LogInformation($"• Департаментов: {departmentsCount}");
                        logger.LogInformation($"• Аудиторий: {auditoriaCount}");

                        // 🔹 ДОБАВЛЯЕМ БАЗОВЫЕ ДАННЫЕ ЕСЛИ ИХ НЕТ
                        InitializeBasicData(context, logger);
                    }
                    else
                    {
                        logger.LogError("❌ Не удалось подключиться к базе данных");
                    }
                }
                catch (Exception ex)
                {
                    var logger = services.GetRequiredService<ILogger<Startup>>();
                    logger.LogError(ex, "❌ Ошибка при инициализации базы данных");
                }
            }
        }

        private void InitializeBasicData(universitydbContext context, ILogger logger)
        {
            try
            {
                bool dataAdded = false;

                // 🔹 БАЗОВЫЙ ДЕПАРТАМЕНТ
                if (context.Departments.Count() == 0)
                {
                    context.Departments.Add(new Department { Name = "АИИТ" });
                    context.SaveChanges();
                    logger.LogInformation("✅ Создан базовый департамент 'АИИТ'");
                    dataAdded = true;
                }

                // 🔹 БАЗОВЫЕ АУДИТОРИИ
                if (context.Auditoria.Count() == 0)
                {
                    context.Auditoria.Add(new Auditorium { Name = "101" });
                    context.Auditoria.Add(new Auditorium { Name = "102" });
                    context.Auditoria.Add(new Auditorium { Name = "201" });
                    context.Auditoria.Add(new Auditorium { Name = "202" });
                    context.Auditoria.Add(new Auditorium { Name = "301" });
                    context.SaveChanges();
                    logger.LogInformation("✅ Созданы базовые аудитории: 101, 102, 201, 202, 301");
                    dataAdded = true;
                }

                if (dataAdded)
                {
                    logger.LogInformation("✅ База данных инициализирована базовыми данными");
                }
                else
                {
                    logger.LogInformation("✅ База данных уже содержит необходимые данные");
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "❌ Ошибка при инициализации базовых данных");
            }
        }
    }
}