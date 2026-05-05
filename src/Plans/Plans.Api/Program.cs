using Microsoft.EntityFrameworkCore;
using Plans.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<PlansDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("PlansDb")));

var app = builder.Build();

app.UseHttpsRedirection();

app.Run();
