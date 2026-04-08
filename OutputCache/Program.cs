// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
using Microsoft.AspNetCore.OutputCaching;

using StackExchange.Redis;

Console.WriteLine("Output Cache");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IDapperContext, DapperContext>();

// Add Output Cache backed by Redis
string? redisConnectionString = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrEmpty(redisConnectionString))
{
   builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnectionString));
}

builder.Services.AddOutputCache(options =>
{
   options.SizeLimit = 1000 * 1024;

   options.DefaultExpirationTimeSpan = TimeSpan.FromMinutes(5);
   options.AddPolicy("short", policy => policy.Expire(TimeSpan.FromSeconds(10)));
   options.AddPolicy("medium", policy => policy.Tag("neighborhoods").Expire(TimeSpan.FromSeconds(30)));
   options.AddPolicy("neighborhood", policy => policy.Tag("neighborhood").SetVaryByRouteValue("name").Expire(TimeSpan.FromSeconds(20)));
});

var app = builder.Build();

app.UseHttpsRedirection();

app.UseOutputCache();


app.MapGet(pattern: "/Neighborhood", async (IDapperContext dapperContext) =>
{
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      return Results.Ok(await connection.QueryWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood]", commandType: CommandType.Text));
   }
}).WithName("NeighborhoodList").CacheOutput("medium");


app.MapGet(pattern: "/NeighborhoodPolicy/{name}", async (string name, IDapperContext dapperContext) =>
{
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      var neighborhood = await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood] WHERE name = @Name", param: new { name = name.ToLowerInvariant() }, commandType: CommandType.Text);

      return neighborhood is null
           ? Results.NotFound() : Results.Ok(neighborhood);
   }
}).WithName("NeighborhoodName").CacheOutput("neighborhood");


app.MapGet(pattern: "/NeighborhoodVaryByRoute/{name}", async (string name, IDapperContext dapperContext) =>
{
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      var neighborhood = await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood] WHERE name = @Name", param: new { name = name.ToLowerInvariant() }, commandType: CommandType.Text);

      return neighborhood is null
           ? Results.NotFound() : Results.Ok(neighborhood);
   }
}).WithName("NeighborhoodVaryByRoute").CacheOutput(c => c
   .Expire(TimeSpan.FromSeconds(40)).SetVaryByRouteValue("name"));


app.MapGet(pattern: "/NeighborhoodVaryByHeader/{name}", async (string name, IDapperContext dapperContext) =>
{
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      var neighborhood = await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood] WHERE name = @Name", param: new { name = name.ToLowerInvariant() }, commandType: CommandType.Text);

      return neighborhood is null
           ? Results.NotFound() : Results.Ok(neighborhood);
   }
}).WithName("NeighborhoodVaryByHeader").CacheOutput(c => c
   .Expire(TimeSpan.FromSeconds(40)).SetVaryByHeader("UserID").SetVaryByRouteValue("name"));


app.MapDelete("/Neighborhood", async (IOutputCacheStore cache, CancellationToken ct) =>
{
   await cache.EvictByTagAsync("neighborhoods", ct);

   return Results.NoContent();
}).WithName("NeighborhoodEvictByTagNeighborhoods");

app.Run();


internal record NeighborhoodDto
{
   public long Id { get; init; }
   public byte[] Version { get; init; } = [];
   public Guid Uid { get; init; } = Guid.Empty;
   public string Url { get; init; } = string.Empty;
   public string Name { get; init; } = string.Empty;

}