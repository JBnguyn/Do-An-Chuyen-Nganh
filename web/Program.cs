using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using AutoPartsManagement.Data.Context;
using AutoPartsManagement.Data.Seed;
using AutoPartsManagement.Services.Implementations;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Web.Identity;
using AutoPartsManagement.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

// RequireConfirmedAccount = false: đăng ký xong đăng nhập được ngay (đồ án không có gửi email xác nhận)
builder.Services.AddDefaultIdentity<IdentityUser>(options => options.SignIn.RequireConfirmedAccount = false)
    .AddRoles<IdentityRole>()                    // bật phân quyền theo role (Admin / User)
    .AddUserManager<AppUserManager>()            // tài khoản mới tự được gán role "User"
    .AddErrorDescriber<VietnameseIdentityErrorDescriber>() // thông báo lỗi tiếng Việt
    .AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.AddControllersWithViews();

// Admin khóa tài khoản / đặt lại mật khẩu thì phiên đăng nhập cũ của tài khoản đó hết hiệu lực trong vòng 1 phút
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

// Bắt buộc đăng nhập cho MỌI trang. Trang nào cho phép vào tự do thì gắn [AllowAnonymous]
// (Đăng nhập, Đăng ký, trang lỗi, ...). Chưa đăng nhập sẽ tự chuyển sang trang Đăng nhập.
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// === Tầng Service (nghiệp vụ) ===
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<IBrandService, BrandService>();
builder.Services.AddScoped<ISupplierService, SupplierService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IMaintenanceService, MaintenanceService>();
builder.Services.AddScoped<IImportService, ImportService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IBotSettingService, BotSettingService>(); // cấu hình trợ lý chat
builder.Services.AddScoped<IConversationService, ConversationService>(); // lưu hội thoại, chuyển nhân viên
builder.Services.AddScoped<IChatOrderFlow, ChatOrderFlow>();             // bot chốt đơn, tra đơn trong chat
builder.Services.AddScoped<IFaqService, FaqService>();
builder.Services.AddScoped<IUserAccountService, UserAccountService>();   // Admin quản lý / xóa tài khoản                   // câu hỏi thường gặp

// === Trợ lý hỏi đáp (khung chat ở góc màn hình) ===
// Muốn dùng AI: đặt khóa Anthropic:ApiKey bằng User Secrets (không ghi khóa vào appsettings.json).
builder.Services.AddHttpClient<IChatAssistant, ChatAssistant>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddScoped<IImageStorage, ImageStorage>();

// === Bot Zalo (Zalo Bot Manager), dùng chung bộ xử lý với khung chat web ===
// Xem docs/zalo-bot.md.
// Admin kết nối bot ở trang /Zalo (token mã hóa trong DB); mục "Zalo" trong User Secrets chỉ là dự phòng.
builder.Services.Configure<ZaloOptions>(builder.Configuration.GetSection("Zalo"));
builder.Services.AddMemoryCache();
builder.Services.AddScoped<ZaloConnectionStore>();
builder.Services.AddHttpClient<ZaloClient>(c => c.Timeout = TimeSpan.FromSeconds(20))
    .RemoveAllLoggers(); // URL gọi Zalo có chứa Bot Token -> không ghi ra log
builder.Services.AddHttpClient(ZaloTyping.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(5))
    .RemoveAllLoggers();
builder.Services.AddScoped<ZaloBot>();
builder.Services.AddSingleton<ZaloInbox>();
builder.Services.AddHostedService<ZaloWorker>();

// === Chăm sóc xe qua Zalo: liên kết tài khoản, tự nhắc bảo dưỡng mỗi ngày lúc 9:00 ===
builder.Services.AddScoped<IZaloCareService, ZaloCareService>();
builder.Services.AddSingleton<ZaloLinkCodes>();
builder.Services.AddScoped<ZaloReminderSender>();
builder.Services.AddHostedService<ZaloReminderJob>();

var app = builder.Build();

// === Tự áp dụng Migrations và tạo dữ liệu mẫu (chỉ khi database còn trống) ===
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    try
    {
        await db.Database.MigrateAsync();
        await DbSeeder.SeedAsync(db);
        await IdentitySeeder.SeedAsync(scope.ServiceProvider); // tạo role Admin/User + tài khoản mẫu
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Lỗi khi khởi tạo database / dữ liệu mẫu.");
    }
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles(); // phục vụ ảnh upload trong wwwroot/uploads (tạo lúc chạy, không có trong static assets manifest)
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets().AllowAnonymous(); // css, js, ảnh luôn tải được (kể cả trang đăng nhập)

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Shop}/{action=Index}/{id?}") // trang mặc định: cửa hàng
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();