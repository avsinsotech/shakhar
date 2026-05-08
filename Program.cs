
using AVSBackend.Data;
using AVSBackend.Helpers;
using AVSBackend.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using System.Reflection;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// 🔥 DATABASE (PostgreSQL ONLY)
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// 🔥 SET ENCRYPTION KEY (IMPORTANT FIX)
EncryptionHelper.EncryptionKey =
    builder.Configuration["EncryptionSettings:EncryptionKey"]
    ?? throw new InvalidOperationException("EncryptionKey is not configured in appsettings.json.");

// 🔥 SERVICES
builder.Services.AddScoped<IAadharService, AadharService>();
builder.Services.AddScoped<IPanService, PanService>();
builder.Services.AddScoped<ISmsService, GrowwSaaS_SmsService>();
builder.Services.AddScoped<IDocumentService, DocumentService>();
builder.Services.AddScoped<IMembershipApplicationService, MembershipApplicationService>();
builder.Services.AddScoped<IFrdService, FrdService>();
builder.Services.AddScoped<ISavingsAccountService, SavingsAccountService>();
builder.Services.AddScoped<ILoanApplicationService, LoanApplicationService>();
builder.Services.AddScoped<IMobileRechargeService, MobileRechargeService>();
builder.Services.AddScoped<IRDAccountService, RDAccountService>();
builder.Services.AddScoped<IFastTagService,               FastTagService>();   // ← NEW
builder.Services.AddScoped<IFundTransferService,        FundTransferService>();   // ← NEW


// 🔥 CONTROLLERS
builder.Services.AddControllers();

// 🔥 SWAGGER
builder.Services.AddEndpointsApiExplorer(); 

builder.Services.AddSwaggerGen(c =>
  {
      var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
      var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
      c.IncludeXmlComments(xmlPath);
  });


builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Sahkar API",
        Version = "v1",
        Description = "Backend API for sahkar Banking for Cooperative Growth",
    });
});

// 🔥 HTTP CLIENTS
builder.Services.AddHttpClient<ISmsService, GrowwSaaS_SmsService>();
builder.Services.AddHttpClient<IAadharService, AadharService>();
builder.Services.AddHttpClient<IPanService, PanService>();

var app = builder.Build();

// 🔥 PIPELINE
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "CoopSeva API v1");
    c.RoutePrefix = "swagger";
});

// Static files (React etc.)
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthorization();

app.MapControllers();

app.Run();