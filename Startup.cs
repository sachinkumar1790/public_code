using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Net.Http.Headers;
using Newtonsoft.Json;
using Rooster.Authorization;
using Rooster.Customer;
using Rooster.Data;
using Rooster.Data.Repositories;
using Rooster.ECommerce;
using Rooster.Entities;
using Rooster.Extensions;
using Rooster.Extensions.Aws;
using Rooster.Extensions.Aws.DynamoDB.Interfaces;
using Rooster.Extensions.Aws.DynamoDB.Repositories;
using Rooster.Filters;
using Rooster.Processing;
using Rooster.Services;
using Rooster.Services.Options;
using Rooster.Services.Reporting;
using Rooster.Utilities.OpenTelemetery;
using Rooster.Web.Models.Payment;
using Rooster.Web.ModelServices.Reporting;
using Rooster.Web.ModelServices.ScheduledReport;
using Rooster.Web.MVC;
using Serilog;
using System;
using System.IdentityModel.Tokens.Jwt;
using System.Threading.Tasks;
using Rooster.Options;
using AccessHandler = Rooster.Authorization.AccessHandler;
using RoosterEnvironmentOptions = Rooster.Configuration.RoosterEnvironmentOptions;
using SameSiteMode = Microsoft.AspNetCore.Http.SameSiteMode;
using Rooster.Web.MVC.Site.Filters;

namespace Rooster
{
    public class Startup
    {
        private readonly IdentityOptions identityOptions;

        private readonly Extensions.Aws.SecretsManager SecretsProvider;

        public Startup(IConfiguration configuration, IWebHostEnvironment env)
        {
            SecretsProvider = new Extensions.Aws.SecretsManager(configuration, "AwsSecrets:Client");

            Configuration = configuration;
            Environment = env;
            ApiUrl = Configuration.GetValue<string>("ApiUrl");
            identityOptions = Configuration.GetSection("Identity").Get<IdentityOptions>();
            DisableClaims = env.IsDevelopment() && identityOptions.DisableClaims;
            IsProduction = env.IsProduction() || env.IsEnvironment("Aws");
            awsImagePath = Configuration.GetValue<string>("awsImagePath:path");
            returnAwsImagePath = Configuration.GetValue<string>("awsImagePath:returnpath");
            awsHelpTopicImagePath = Configuration.GetValue<string>("awsImagePath:helptopicpath");
            workspaceid = Configuration.GetValue<string>("IntercomChat:workspaceid");
            DefaultPageLength = Configuration.GetValue<int>("pagging:DefaultPageLength");
            CategoryPageSize = Configuration.GetValue<int>("pagingAssets:CategoryPageSize");
            SubCategoryPageSize = Configuration.GetValue<int>("pagingAssets:SubCategoryPageSize");
            AssetPageSize = Configuration.GetValue<int>("pagingAssets:AssetPageSize");
            AssetSearchDropDown = Configuration.GetValue<int>("pagingSearchAssetDropDown:pageSize");
            UiUrl = Configuration.GetValue<string>("RoosterEnvironment:UiUri");            
            IdentityUri = Configuration.GetValue<string>("RoosterEnvironment:IdentityUri");
            ShopifyUrl= Configuration.GetValue<string>("AwsSecrets:ShopifyUrl");
            BlazorUiUrl = Configuration.GetValue<string>("RoosterEnvironment:BlazorUiUrl");
        }

        public IWebHostEnvironment Environment { get; }
        public static bool DisableClaims { get; private set; }
        public static string ApiUrl { get; private set; }
        public static string UiUrl { get; private set; }
        public static string IdentityUri { get; private set; }
        public static bool IsProduction { get; private set; }
        public static string awsImagePath { get; set; }

        public static string awsHelpTopicImagePath { get; set; }
        public static string returnAwsImagePath { get; set; }
        public static string workspaceid { get; set; }
        public static int DefaultPageLength { get; set; }
        public static int CategoryPageSize { get; set; }
        public static int SubCategoryPageSize { get; set; }
        public static int AssetPageSize { get; set; }
        public static int AssetSearchDropDown { get; set; }
        public static string BlazorUiUrl { get; private set; }
        public static string ShopifyUrl { get; set; }

        public IConfiguration Configuration { get; }

        // This method gets called by the runtime. Use this method to add services to the container.
        public void ConfigureServices(IServiceCollection services)
        {
            services.Configure<CookiePolicyOptions>(options =>
            {
                options.CheckConsentNeeded = context => true;
                options.MinimumSameSitePolicy = SameSiteMode.None;
                options.Secure = CookieSecurePolicy.Always;
            });

            // The TempData provider cookie is not essential. Make it essential
            // so TempData is functional when tracking is disabled.
            services.Configure<CookieTempDataProviderOptions>(options => { options.Cookie.IsEssential = true; });

            services.AddMemoryCache();

            // rooster contexts are from Rooster.Web.MVC
            services.ConfigureRoosterContextOptions(o =>
            {
                // used to configure cookies
                o.CookieDomain = identityOptions.CookieDomain ?? "roostertracking.com";
            });
            services.AddRoosterContexts();

            services.AddHsts(options =>
            {
                options.IncludeSubDomains = true;
                options.MaxAge = TimeSpan.FromDays(365);
            });

            services.Configure<SecretsManagerClientOptions>(o =>
            {
                o.AccessKey = Configuration.GetValue<string>("AwsSecrets:Client:AccessKey");
                o.Region = Configuration.GetValue<string>("AwsSecrets:Client:Region");
                o.SecretKey = Configuration.GetValue<string>("AwsSecrets:Client:SecretKey");
            });

            services.Configure<DeviceConfigSettingRepositoryOptions>(o =>
            {
                o.ConfigSQSURL = IsProduction
                    ? Configuration.GetValue<string>("ConfigSQSURL:live_Url")
                    : Configuration.GetValue<string>("ConfigSQSURL:deve_Url");
            });


            // configure current PaymentProvider
            services.Configure<PaymentProviderOptions>(o => { o.DefaultProvider = PaymentProviderTypes.Stripe; });
            services.Configure<RoosterEnvironmentOptions>(
                Configuration.GetSection(RoosterEnvironmentOptions.RoosterEnvironment));

            services.Configure<ConnectionStringOptions>(o =>
            {
                o.ContentDbConnectionString = SecretsProvider.GetSecret("AwsSecrets:Content");
                o.TrackerReadOnlyDbConnectionString = SecretsProvider.GetSecret("AwsSecrets:TrackerReadOnly");
                o.TrackerDbConnectionString = SecretsProvider.GetSecret("AwsSecrets:Tracker");
            });

            services.Configure<ApiConnectionOptions>(o =>
            {
                o.Url = SecretsProvider.GetSecret("ApiUrl");
                o.Key = SecretsProvider.GetSecret("AwsSecrets:AuthorizeApiKey");
                o.Secret = SecretsProvider.GetSecret("AwsSecrets:AuthorizeApiSecret");
            });

            // configure current PaymentProvider
            services.Configure<PaymentProviderOptions>(o => { o.DefaultProvider = PaymentProviderTypes.Stripe; });

            services.Configure<PaymentProvider.PaymentProviderOptions>(o =>
            {
                o.DefaultProvider = EnumHelper.PaymentProviderTypes.Stripe;
            });

            services.Configure<FormOptions>(fo =>
            {
                fo.ValueCountLimit = 8192;
            });

            // configure Stripe options
            services.AddStripeServices(o =>
            {
                o.PublishableKey = Configuration.GetValue<string>("Stripe:ApiPublicClientKey");
                o.SecretKey = Configuration.GetValue<string>("Stripe:ApiSecretClientKey");
            });

            services.AddControllersWithViews().AddRazorRuntimeCompilation();
            services.AddSingleton<IAuthorizationPolicyProvider, AccessPolicyProvider>();
            services.AddScoped<IAuthorizationHandler, AccessHandler>();
            services.AddSingleton<IViewRenderService, ViewRenderService>();
            services.AddScoped<IAssetCategoryWithFilteringRepository, AssetCategoryWithFilteringRepository>();

            services.AddMvc(o => o.EnableEndpointRouting = false)
                .AddNewtonsoftJson(x => x.SerializerSettings.ReferenceLoopHandling = ReferenceLoopHandling.Ignore);

            if (Configuration.GetValue("IsLoadBalanced", false))
                services.AddDataProtection()
                    .PersistKeysToAWSSystemsManager(Configuration.GetValue<string>("AwsSSMDataProtectionKey"));

            JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
            services.AddAuthentication(options =>
                {
                    options.DefaultScheme = "Cookies";
                    options.DefaultChallengeScheme = "oidc";
                })
                .AddCookie("Cookies", options =>
                {
                    if (!string.IsNullOrWhiteSpace(identityOptions.CookieDomain))
                        options.Cookie.Domain = identityOptions.CookieDomain;

                    options.Cookie.SameSite = SameSiteMode.None;
                    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                    options.Cookie.IsEssential = true;
                    Log.Information($"identityOptions:{options.Cookie.Domain}");
                })
                .AddOpenIdConnect("oidc", options =>
                {
                    options.Authority = identityOptions.Authority;
                    options.RequireHttpsMetadata = true;

                    options.ClientId = identityOptions.ClientId;
                    options.ClientSecret = SecretsProvider.GetSecret("AwsSecrets:IdentityUISecret");
                    Log.Information($"identityOptions:{options.ClientId}");
                    Log.Information($"identityOptions:{options.ClientSecret}");

                    options.SaveTokens = true;
                    options.ResponseType = "code id_token";


                    // ??? don't know about the rest of this stuff
                    options.UseTokenLifetime = true;
                    options.Scope.Add(identityOptions.Scope);
                    options.ClaimActions.MapJsonKey("website", "website");
                    options.AuthenticationMethod = OpenIdConnectRedirectBehavior.FormPost;

                    options.Events.OnRedirectToIdentityProvider = context =>
                    {
                        context.ProtocolMessage.Prompt = "login";
                        return Task.CompletedTask;
                    };

                    options.Events.OnRemoteFailure = context =>
                    {
                        Log.Error($"OnRemoteFailure:{context.Failure?.Message}");
                        return Task.CompletedTask;
                    };
                })
                .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.Authority = identityOptions.Authority;
                    options.Audience = identityOptions.Scope;
                    options.TokenValidationParameters.ValidTypes = new[] { "at+jwt" };
                });

            services.AddHttpClient();
            services.AddScoped<AdminActionFilter>();
            services.AddScoped<RADActionFilter>();
            services.AddScoped<ActionFilter>();
            services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
            services.AddScoped<IReportModelService, ReportModelService>();
            services.AddSingleton(SecretsProvider);

            services.AddAvalaraTaxServices(o =>
            {
                o.AccountID = SecretsProvider.GetSecret("AwsSecrets:Avalara:AccountID");
                o.LicenseKey = SecretsProvider.GetSecret("AwsSecrets:Avalara:LicenseKey");
                o.CompanyCode = SecretsProvider.GetSecret("AwsSecrets:Avalara:CompanyCode");
                o.IsSandboxEnvironment = !IsProduction;
            });

            services.AddPdfCrowdServices(o =>
            {
                o.UserName = Configuration.GetValue<string>("PdfClient:UserName");
                o.ApiKey = Configuration.GetValue<string>("PdfClient:ApiKey");
            });

            services.AddSendGridService(o =>
            {
                o.SendGridApiKey = Configuration.GetValue<string>("SendGrid:SendGridAPI");
                o.FromEmail = Configuration.GetValue<string>("SendGrid:FromAddress");
                o.FromName = Configuration.GetValue<string>("SendGrid:FromName");
            });

            services.AddShopifyService(ops =>
            {
                ops.ShopifyUrl = SecretsProvider.GetSecret("AwsSecrets:ShopifyUrl");
                ops.ShopifyAccessToken = SecretsProvider.GetSecret("AwsSecrets:ShopifyAccessToken");
            });

            services.AddDataRepositories();

            services.ConfigureDomainServices(
                appOps =>
                {
                    appOps.ImagePath = Configuration.GetValue<string>("EmailImageAttachPath");
                    appOps.IsProduction = IsProduction;
                },
                ckoutOps =>
                {
                    ckoutOps.EmailImageAttachPath = Configuration.GetValue<string>("EmailImageAttachPath");
                    ckoutOps.Subject = Configuration.GetValue<string>("EmailSubject");
                    ckoutOps.ToEmail = Configuration.GetValue<string>("ExpiditorsEmail");
                    ckoutOps.LoggingEmail = Configuration.GetValue<string>("loggingemail");
                },
                emailNotifierOps =>
                {
                    emailNotifierOps.AccountEmail = Configuration.GetValue<string>("EmailNotifier:AccountEmailTest");
                },
                imagePathServiceOps =>
                {
                    imagePathServiceOps.ImagePath = Configuration.GetValue<string>("EmailImageAttachPath");
                },
                shippoOps => { shippoOps.ShippoToken = SecretsProvider.GetSecret("AwsSecrets:Shippo:Token"); },
                avalaraOps =>
                {
                    avalaraOps.AccountID = SecretsProvider.GetSecret("AwsSecrets:Avalara:AccountID");
                    avalaraOps.LicenseKey = SecretsProvider.GetSecret("AwsSecrets:Avalara:LicenseKey");
                    avalaraOps.CompanyCode = SecretsProvider.GetSecret("AwsSecrets:Avalara:CompanyCode");
                    avalaraOps.IsSandboxEnvironment =
                        bool.Parse(SecretsProvider.GetSecret("AwsSecrets:Avalara:IsSandbox"));
                },
                zipItOps =>
                {
                    zipItOps.UserName = SecretsProvider.GetSecret("AwsSecrets:ZipItUsername");
                    zipItOps.Password = SecretsProvider.GetSecret("AwsSecrets:ZipItPassword");
                }
            );

            services.ConfigureShippoServices(shippoOps =>
            {
                shippoOps.ShippoToken = SecretsProvider.GetSecret("AwsSecrets:Shippo:Token");
            });

            var logGroupName = Configuration.GetValue<string>("CloudWatchLogFile");

            services.AddDomainServices(logGroupName); // service apis

            services.Configure<Services.RoosterEnvironmentOptions>(
                Configuration.GetSection(Services.RoosterEnvironmentOptions.RoosterEnvironment));

            services.AddCustomerDomain();
            services.AddECommerceServices();
            services.ECommerceDependenciesRegister();

            services.AddModelServices();

            services.Configure<AppOptions>(o =>
            {
                o.IsProduction = IsProduction;
                o.EmailAttachmentPath = Configuration.GetValue<string>("EmailImageAttachPath");
                o.ImagePath = Configuration.GetValue<string>("awsImagePath:path");
            });
            services.AddShippoServices();
            services.AddSingleton<IScheduledReportModelService, ScheduledReportModelService>();
            services.AddSingleton<IScheduledWorker, ReportExampleScheduledWorker>();
            services.AddSingleton<IScheduledTaskWorker<ScheduledEmail>, ScheduledEmailWorker>();

            services.ConfigureEmail(Configuration);
            services.AddFeatures(Configuration);
            services.AddGlobalAlerts(Configuration);
            services.AddPaymentAlert();

            services.AddSingleton<IStartupFilter, FeaturesStartupFilter>();
            services.AddOpenTelemetryService(Environment);
        }

        // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            app.Use(async (ctx, next) =>
            {
                if (!env.IsDevelopment())
                    ctx.Response.Headers.Add("Content-Security-Policy",
                        "default-src * 'unsafe-inline' 'unsafe-eval' data: blob:;");
                ctx.Response.Headers.Add("X-Content-Type-Options", "nosniff");
                ctx.Response.Headers.Add("X-Frame-Options", "SAMEORIGIN");
                ctx.Response.Headers.Add("X-XSS-Protection", "1; mode=block");
                ctx.Response.Headers.Add("Cache-Control", "no-store");
                ctx.Response.Headers.Add("Pragma", "no-cache");
                ctx.Response.Headers.Add("Expect-CT", "enforce");
                await next();
            });
            var headerOptions = new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.All
            };
            headerOptions.KnownNetworks.Clear();
            headerOptions.KnownProxies.Clear();
            //app.UseMiddleware<RedirectMiddleware>();
            app.UseForwardedHeaders(headerOptions);

            if (env.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }
            else
            {
                app.UseStatusCodePagesWithReExecute("/error/{0}");
                app.UseExceptionHandler("/error/500");
                app.UseHsts();
            }

            app.UseCookiePolicy();

            app.UseAuthentication();
            app.UseHttpsRedirection();
            var provider = new FileExtensionContentTypeProvider();
            provider.Mappings.Add(".properties", "application/octet-stream");

            app.UseStaticFiles(new StaticFileOptions
            {
                OnPrepareResponse = ctx =>
                {
                    const int durationInSeconds = 3600 * 24; // seconds in an hour times number of hours
                    ctx.Context.Response.Headers[HeaderNames.CacheControl] = $"public,max-age={durationInSeconds}";
                },
                ContentTypeProvider = provider
            });
            
            app.UseMvc(routes =>
            {
                routes.MapAreaRoute(
                    "HealthRouteClean",
                    "admin",
                    "admin/health",
                    new { controller = "SystemHealth", action = "Index" });

                routes.MapAreaRoute(
                    "areas-admin-legacy",
                    "admin",
                    "{action=Index}/{id?}",
                    new { Controller = "LegacyAdmin" });

                routes.MapAreaRoute(
                    "areas-admin-general",
                    "admin",
                    "{controller=LegacyAdmin}/{action=Index}/{id?}");

                routes.MapRoute(
                    "default",
                    "{controller=Home}/{action=Index}/{id?}");
            });
            AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        }
    }
}