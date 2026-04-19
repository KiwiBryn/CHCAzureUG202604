// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
Console.WriteLine("Summary Cache");

#region CACHE_KEY_TAG_DEFINITIONS
string CacheKeyForNeighborhoods() => "neighborhoods";
string CacheTagForNeighborhoods() => "neighborhoods";

string CacheKeyForNeighborhood(string name) => $"neighborhood-{name.ToLowerInvariant()}";
string CacheTagForNeighborhood(string name) => $"neighborhood-{name.ToLowerInvariant()}";
#endregion

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IDapperContext, DapperContext>();

#region CACHE_OPTIONS
builder.Services.AddHybridCache();
builder.Services.Configure<HybridCacheOptions>(builder.Configuration.GetSection("HybridCacheOptions"));
#endregion

#region REDIS_SUPPORT
string? redisConnectionString = builder.Configuration.GetConnectionString("RedisConnectionString");
if (!string.IsNullOrEmpty(redisConnectionString))
{
   builder.Services.AddStackExchangeRedisCache(options =>
   {
      options.Configuration = redisConnectionString;
   });
}
#endregion

var app = builder.Build();

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
   app.UseDeveloperExceptionPage();
}


app.MapGet(pattern: "/Neighborhoods", async (IDapperContext dapperContext, HybridCache hybridCache, CancellationToken ct) =>
{
   return Results.Ok(await hybridCache.GetOrCreateAsync<List<NeighborhoodDto>>(CacheKeyForNeighborhoods(), async entry =>
   {
      using (var connection = dapperContext.ConnectionReadCreate())
      {
         return [.. await connection.QueryWithRetryAsync<NeighborhoodDto>(new Dapper.CommandDefinition("[Boundary].[ListByName]", commandType: CommandType.StoredProcedure, cancellationToken: ct))];
      }
   }, tags: [CacheTagForNeighborhoods()], cancellationToken: ct));
}).WithName("NeighborhoodList");


app.MapGet(pattern: "/Neighborhoods/{name}", async (string name, IDapperContext dapperContext, HybridCache hybridCache, CancellationToken ct) =>
{
   var neighborhood = await hybridCache.GetOrCreateAsync<NeighborhoodDto>(CacheKeyForNeighborhood(name), async entry =>
   {
      using (var connection = dapperContext.ConnectionReadCreate())
      {
         return await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>("[Boundary].[ForName]", param: new { name }, commandType: CommandType.StoredProcedure);
      }
   }, tags: [CacheTagForNeighborhood(name)], cancellationToken: ct);

   if (neighborhood is null)
   {
      return Results.NotFound();
   }
   return Results.Ok(neighborhood);
}).WithName("NeighborhoodNameLookup");


app.MapDelete("/Neighborhoods/", async (HybridCache hybridCache, CancellationToken ct) =>
{
   await hybridCache.RemoveAsync(CacheKeyForNeighborhoods(), cancellationToken: ct);

   return Results.NoContent();
}).WithName("NeighborhoodsRemove");


app.MapDelete("/Neighborhoods/{name}", async (string name, HybridCache hybridCache, CancellationToken ct) =>
{
   await hybridCache.RemoveByTagAsync([CacheTagForNeighborhood(name), CacheTagForNeighborhoods()], cancellationToken: ct);

   return Results.NoContent();
}).WithName("NeighborhoodNameRemove");


app.Run();

internal record NeighborhoodDto
{
   public Guid Uid { get; init; } = Guid.Empty;
   public string Url { get; init; } = string.Empty;
   public string Name { get; init; } = string.Empty;
}