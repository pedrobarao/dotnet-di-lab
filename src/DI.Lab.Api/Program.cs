using DI.Lab.Core;
using DI.Lab.Infra;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddCore(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.MapOpenApi();

app.UseHttpsRedirection();

app.Use(async (context, next) =>
{
    var caller = context.RequestServices.GetRequiredService<CallerContext>();
    var callerId = context.Request.Headers["Client-Id"].ToString();
    caller.Set(callerId);
    await next();
});

app.MapPost("/execute", (ICoreService coreService) => Results.Ok((object?)coreService.Execute()));

app.Run();
