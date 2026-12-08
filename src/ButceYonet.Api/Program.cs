using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ButceYonet.Api.Infrastructure;
using ButceYonet.Application.Infrastructure.Configuration;
using DotBoil;
using DotBoil.Configuration;
using DotBoil.Entities;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Tarihler uygulama duvar saatine (Europe/Istanbul) normalize edilir; bkz. AppTime.
builder.Services
    .AddControllers(options => options.ModelBinderProviders.Insert(0, new AppDateTimeModelBinderProvider()))
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new AppDateTimeJsonConverter()));

builder.Services.AddButceYonetRateLimiting();

await builder.AddDotBoil();

var jwtOptions = DotBoilApp.Configuration.GetConfigurations<JwtOptions>();

DotBoilApp
    .Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateActor = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            ClockSkew = TimeSpan.Zero,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey)),
        };
        options.Events = new JwtBearerEvents()
        {
            OnChallenge = context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";

                var response = BaseResponse.Response(
                    new { },
                    HttpStatusCode.Unauthorized);

                return context.Response.WriteAsync(
                    JsonSerializer.Serialize(response));
            },
            OnForbidden = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";

                var response = BaseResponse.Response(
                    new { },
                    HttpStatusCode.Forbidden);

                return context.Response.WriteAsync(
                    JsonSerializer.Serialize(response));
            }
        };
    });

DotBoilApp
    .Services
    .AddAuthorization();

var app = builder.Build();

await app.UseDotBoil();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();

app.Run();