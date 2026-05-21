using Plans.Api.Endpoints;
using Plans.Api.Exceptions;
using Plans.Application;
using Plans.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<NotFoundExceptionHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();

app.MapTenantEndpoints();
app.MapPlanEndpoints();
app.MapApiKeyEndpoints();

app.Run();
