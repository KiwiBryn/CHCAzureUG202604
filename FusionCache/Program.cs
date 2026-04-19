// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
using Microsoft.Extensions.Caching.StackExchangeRedis;

using ZiggyCreatures.Caching.Fusion;
using ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

Console.WriteLine("Fusion Cache");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddSingleton<IDapperContext, DapperContext>();

string redisConnectionString = builder.Configuration.GetConnectionString("Redis")
   ?? throw new InvalidOperationException("Redis connection string 'Redis' is required.");

builder.Services.AddFusionCache()
    .WithDistributedCache(new RedisCache(new RedisCacheOptions { Configuration = redisConnectionString }))
    .WithBackplane(new RedisBackplane(new RedisBackplaneOptions { Configuration = redisConnectionString }))
   .WithSerializer(new FusionCacheSystemTextJsonSerializer())
    .WithOptions(options =>
    {
       options.DefaultEntryOptions = new FusionCacheEntryOptions
       {
          Duration = TimeSpan.FromMinutes(5),

          // Recommended defaults
          IsFailSafeEnabled = true,
          FailSafeMaxDuration = TimeSpan.FromMinutes(30),
          FailSafeThrottleDuration = TimeSpan.FromSeconds(30)
       };
    });

var app = builder.Build();

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
   app.MapOpenApi();
}

app.MapGet(pattern: "/Neighborhoods/", async (IDapperContext dapperContext, IFusionCache fusionCache, CancellationToken ct) =>
{
   string[] tags = ["NeighborhoodList"];

   return Results.Ok(await fusionCache.GetOrSetAsync<List<NeighborhoodDto>>("Neighborhoods", async entry =>
   {
      using (var connection = dapperContext.ConnectionReadCreate())
      {
         return [.. await connection.QueryWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers FROM [Neighborhood]", commandType: CommandType.Text)];
      }
   },
   tags: tags, token: ct));
}).WithName("NeighborhoodList");


app.MapGet(pattern: "/Neighborhoods/{name}", async (string name, IDapperContext dapperContext, IFusionCache fusionCache, CancellationToken ct) =>
{
   var neighborhood = await fusionCache.GetOrSetAsync<NeighborhoodDto?>($"Neighborhood-{name.ToLowerInvariant()}",
      async (ctx, token) =>
      {
         using var connection = dapperContext.ConnectionReadCreate();

         var result = await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(
            sql: "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers FROM [Neighborhood] WHERE name = @Name",
            param: new { name },
            commandType: CommandType.Text);

         if (result is not null)
         {
            ctx.Tags =
            [
               $"Neighborhood-{name.ToLowerInvariant()}",    // tag by name
               $"Neighborhood-uid-{result.Uid}"              // tag by UID
            ];
         }
         return result;
      }, token: ct);

   return neighborhood is null
       ? Results.NotFound()
       : Results.Ok(neighborhood);
}).WithName("NeighborhoodLookup");


app.MapPut(pattern: "/Neighborhoods/{name}", async (string name, IDapperContext dapperContext, IFusionCache fusionCache, CancellationToken ct) =>
{
   using (var connection = dapperContext.ConnectionWriteCreate())
   {
      int count = await connection.ExecuteWithRetryAsync(sql:
         "UPDATE [Neighborhood] SET AreaInSquareKilometers = AreaInSquareKilometers + 0.1 " +
         "WHERE name = @Name", param: new { name }, commandType: CommandType.Text);
      if (count != 1)
      {
         return Results.NotFound();
      }
   }

   await fusionCache.RemoveAsync($"Neighborhood-{name.ToLowerInvariant()}", token: ct);
   await fusionCache.RemoveAsync("Neighborhoods", token: ct);

   return Results.NoContent();
}).WithName("NeighborhoodUpdate");


app.MapDelete(pattern: "/Neighborhoods/", async (IFusionCache fusionCache, CancellationToken ct) =>
{
   await fusionCache.RemoveByTagAsync("NeighborhoodList", token: ct);

   return Results.NoContent();
}).WithName("NeighborhoodsRemove");


app.MapDelete(pattern: "/Neighborhoods/{name}", async (string name, IFusionCache fusionCache, CancellationToken ct) =>
{
   await fusionCache.RemoveAsync("Neighborhoods", token: ct);

   await fusionCache.RemoveAsync($"Neighborhood-{name.ToLowerInvariant()}", token: ct);

   return Results.NoContent();
}).WithName("NeighborhoodRemoveName");


app.MapDelete(pattern: "/Neighborhoods/{id:guid}", async (Guid id, IFusionCache fusionCache, CancellationToken ct) =>
{
   await fusionCache.RemoveByTagAsync($"Neighborhood-uid-{id}", token: ct);

   await fusionCache.RemoveAsync("Neighborhoods", token: ct);

   return Results.NoContent();
}).WithName("NeighborhoodRemoveUid");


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