// Copyright (c) April 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
using Microsoft.AspNetCore.ResponseCompression;

Console.WriteLine("Response Compression");

TimeSpan CacheEntryInvalidationTimeout = TimeSpan.FromMinutes(5);

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IDapperContext, DapperContext>();

builder.Services.AddResponseCompression(o =>
{
   o.EnableForHttps = true;
   o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(new[] { "application/json" });
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
   app.UseDeveloperExceptionPage();
}

app.UseResponseCompression();

app.UseHttpsRedirection();


app.MapGet(pattern: "/Neighborhoods/", async (IDapperContext dapperContext) =>
{
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      return Results.Ok(await connection.QueryWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, AreaInSquareKilometers, Name FROM [Neighborhood]", commandType: CommandType.Text));
   }
}).WithName("NeighborhoodList");

app.Run();


internal record NeighborhoodDto
{
   public long Id { get; init; }
   public byte[] Version { get; init; } = [];
   public Guid Uid { get; init; } = Guid.Empty;
   public string Url { get; init; } = string.Empty;
   public string Name { get; init; } = string.Empty;
   public float AreaInSquareKilometers { get; init; }
}
