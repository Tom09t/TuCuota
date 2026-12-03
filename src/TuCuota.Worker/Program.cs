using TuCuota.Worker;
using TuCuota.BuildingBlocks.Observability;
using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Sports.Persistence;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Quartz;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddTuCuotaObservability(builder.Configuration, "TuCuota.Worker");
builder.Services.AddScoped(_ => TenantContext.Global());
var connectionString = builder.Configuration.GetConnectionString("PostgreSql")
    ?? "Host=localhost;Database=tucuota_unconfigured;Username=unconfigured;Password=unconfigured";
builder.Services.AddDbContext<AccessDbContext>(options => options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "access")));
builder.Services.AddDbContext<SportsDbContext>(options => options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "sports")));
builder.Services.AddDbContext<BillingDbContext>(options => options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "billing")));
builder.Services.AddDbContext<CommercialDbContext>(options => options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "commercial")));
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddScoped<BillingGenerationCoordinator>();
builder.Services.AddScoped<CommercialAlertCoordinator>();
builder.Services.AddQuartz(options =>
{
    options.SchedulerName = "TuCuota.Worker";
    options.SchedulerId = "AUTO";
    options.UsePersistentStore(store =>
    {
        store.UseProperties = true;
        store.UsePostgres(postgres =>
        {
            postgres.ConnectionString = connectionString;
            postgres.TablePrefix = "scheduler.qrtz_";
        });
        store.UseSystemTextJsonSerializer();
        store.UseClustering();
    });
    var jobKey = new JobKey("billing-generation", "billing");
    options.AddJob<BillingGenerationJob>(job => job.WithIdentity(jobKey).StoreDurably());
    options.AddTrigger(trigger => trigger.ForJob(jobKey).WithIdentity("billing-generation-daily", "billing")
        .WithCronSchedule("0 0 3 * * ?", cron => cron.InTimeZone(TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires"))
            .WithMisfireHandlingInstructionFireAndProceed()));
    var alertsKey = new JobKey("commercial-alerts", "commercial");
    options.AddJob<CommercialAlertJob>(job => job.WithIdentity(alertsKey).StoreDurably());
    options.AddTrigger(trigger => trigger.ForJob(alertsKey).WithIdentity("commercial-alerts-daily", "commercial")
        .WithCronSchedule("0 0 3 * * ?", cron => cron.InTimeZone(TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires"))
            .WithMisfireHandlingInstructionFireAndProceed()));
});
builder.Services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

var host = builder.Build();
host.Run();
