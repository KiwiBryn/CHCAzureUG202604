// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
using ZiggyCreatures.Caching.Fusion;
using ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

Console.WriteLine("Fusion Cache");

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddProblemDetails();

builder.Services.AddValidation(); // Supports validation attributes on minimal API endpoints with V10.

builder.Services.AddSingleton<IDapperContext, DapperContext>();

var fusion = builder.Services.AddFusionCache()
    //.WithCacheKeyPrefix("AirBnB-") // Important when using a shared cache to avoid key collisions with other applications
    .WithSerializer(new FusionCacheSystemTextJsonSerializer())
    .WithDefaultEntryOptions(options =>
    {
       options.Duration = TimeSpan.FromMinutes(5);

       // Recommended defaults
       options.IsFailSafeEnabled = true;
       options.FailSafeMaxDuration = TimeSpan.FromMinutes(30);
       options.FailSafeThrottleDuration = TimeSpan.FromSeconds(30);

       // Factory timeouts so fail-safe can serve stale data on slow factories
       options.FactorySoftTimeout = TimeSpan.FromMilliseconds(500);
       options.FactoryHardTimeout = TimeSpan.FromSeconds(2);
    });

string? redisConnectionString = builder.Configuration.GetConnectionString("Redis");

if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
   fusion.WithDistributedCache(
       new RedisCache(new RedisCacheOptions
       {
          Configuration = redisConnectionString
       })
   );
}

string? backplaneConnectionString = builder.Configuration.GetConnectionString("RedisBackplane");

if (!string.IsNullOrWhiteSpace(backplaneConnectionString))
{
   if (string.IsNullOrWhiteSpace(redisConnectionString))
      throw new InvalidOperationException("RedisBackplane requires the Redis distributed cache to be configured.");

   fusion.WithBackplane(
      new RedisBackplane(new RedisBackplaneOptions 
      { 
         Configuration = backplaneConnectionString 
      }));
}

var app = builder.Build();

app.UseHttpsRedirection();


app.MapGet(pattern: "/Neighborhoods", async (IDapperContext dapperContext, IFusionCache fusionCache, CancellationToken ct) =>
{
   string[] tags = ["NeighborhoodList"];

   return TypedResults.Ok(await fusionCache.GetOrSetAsync<List<NeighborhoodReadDto>>("Neighborhoods", async _ =>
   {
      using var connection = dapperContext.ConnectionReadCreate();

      return [.. await connection.QueryWithRetryAsync<NeighborhoodReadDto>(sql: "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers FROM [Neighborhood]")];
   },
   tags: tags, token: ct));
}).WithName("NeighborhoodList");


app.MapGet(pattern: "/Neighborhoods/{name}", async ([MinLength(NeighborhoodLimits.NameLengthMin), MaxLength(NeighborhoodLimits.NameLengthMax)] string name, IDapperContext dapperContext, IFusionCache fusionCache, CancellationToken ct) =>
{
   var neighborhood = await fusionCache.GetOrSetAsync<NeighborhoodReadDto?>($"Neighborhood-{name.ToLowerInvariant()}",
      async (ctx, _) =>
      {
         using var connection = dapperContext.ConnectionReadCreate();

         var result = await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodReadDto>(
            sql: "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers FROM [Neighborhood] WHERE name = @Name",
            param: new { name });

         ctx.Tags = result is not null
            ? [$"Neighborhood-{name.ToLowerInvariant()}", $"Neighborhood-uid-{result.Uid}"]
            : [$"Neighborhood-{name.ToLowerInvariant()}"];

         return result;
      }, token: ct);

   return neighborhood is null
       ? Results.NotFound()
       : TypedResults.Ok(neighborhood);
}).WithName("NeighborhoodLookup");


app.MapPost(pattern: "/Neighborhoods", async ([FromBody] NeighborhoodInsertDto neighborhood, IDapperContext dapperContext, IFusionCache fusionCache, CancellationToken ct) =>
{
   using var connection = dapperContext.ConnectionWriteCreate();

   var uid = await connection.QuerySingleOrDefaultWithRetryAsync<Guid?>(sql:
         "INSERT INTO [Neighborhood] (Name, AreaInSquareKilometers, Url) " +
         "OUTPUT inserted.Uid " +
         "SELECT @Name, @AreaInSquareKilometers, @Url " +
         "WHERE NOT EXISTS (SELECT 1 FROM [Neighborhood] WHERE Name = @Name)",
         param: new { neighborhood.Name, neighborhood.AreaInSquareKilometers, neighborhood.Url });

   if (uid is null)
   {
      return Results.Conflict(new { neighborhood.Name });
   }

   await fusionCache.RemoveByTagAsync("NeighborhoodList", token: ct);
   await fusionCache.RemoveByTagAsync($"Neighborhood-{neighborhood.Name.ToLowerInvariant()}", token: ct);

   return Results.Created(
      $"/Neighborhoods/{Uri.EscapeDataString(neighborhood.Name)}",
      new { Uid = uid.Value, neighborhood.Name });
}).WithName("NeighborhoodInsert");


app.MapPut(pattern: "/Neighborhoods/{name}", async (
   [MinLength(NeighborhoodLimits.NameLengthMin), MaxLength(NeighborhoodLimits.NameLengthMax)] string name,
   [FromBody] NeighborhoodUpdateDto neighborhood,
   IDapperContext dapperContext,
   IFusionCache fusionCache,
   CancellationToken ct) =>
{
   using var connection = dapperContext.ConnectionWriteCreate();

   var count = await connection.ExecuteWithRetryAsync(sql:
         "UPDATE [Neighborhood] " +
         "SET Name = @NameNew, Url = @Url, AreaInSquareKilometers = @AreaInSquareKilometers " +
         "WHERE Name = @Name AND Version = @Version " +
         "  AND NOT EXISTS (" +
         "      SELECT 1 FROM [Neighborhood] " +
         "      WHERE Name = @NameNew AND Name <> @Name);",
      param: new { neighborhood.Version, Name = name, NameNew = neighborhood.Name, neighborhood.Url, neighborhood.AreaInSquareKilometers });

   if (count == 0)
   {
      var exists = await connection.ExecuteScalarWithRetryAsync<int>(
         sql: "SELECT COUNT(1) FROM [Neighborhood] WHERE Name = @Name;",
         param: new { Name = name });

      return exists == 1
         ? Results.Problem(title: "Update conflict.",
                           detail: "Either the row was modified since you read it (stale Version), or the new Name collides with another row.",
                           statusCode: StatusCodes.Status409Conflict)
         : Results.NotFound();
   }

   await fusionCache.RemoveByTagAsync($"Neighborhood-{name.ToLowerInvariant()}", token: ct);
   if (!string.Equals(name, neighborhood.Name, StringComparison.OrdinalIgnoreCase))
   {
      await fusionCache.RemoveByTagAsync($"Neighborhood-{neighborhood.Name.ToLowerInvariant()}", token: ct);
   }
   await fusionCache.RemoveByTagAsync("NeighborhoodList", token: ct);

   return Results.NoContent();
}).WithName("NeighborhoodUpdate");


app.MapDelete(pattern: "/Neighborhoods/purge", async (IFusionCache fusionCache, CancellationToken ct) =>
{
   await fusionCache.RemoveByTagAsync("NeighborhoodList", token: ct);

   return Results.NoContent();
}).WithName("NeighborhoodsRemove");


app.MapDelete(pattern: "/Neighborhoods/{name}", async ([MinLength(NeighborhoodLimits.NameLengthMin), MaxLength(NeighborhoodLimits.NameLengthMax)] string name, IFusionCache fusionCache, CancellationToken ct) =>
{
   await fusionCache.RemoveByTagAsync("NeighborhoodList", token: ct);

   await fusionCache.RemoveByTagAsync($"Neighborhood-{name.ToLowerInvariant()}", token: ct);

   return Results.NoContent();
}).WithName("NeighborhoodRemoveName");


app.MapDelete(pattern: "/Neighborhoods/{id:guid}", async (Guid id, IFusionCache fusionCache, CancellationToken ct) =>
{
   await fusionCache.RemoveByTagAsync("NeighborhoodList", token: ct);

   await fusionCache.RemoveByTagAsync($"Neighborhood-uid-{id}", token: ct);

   return Results.NoContent();
}).WithName("NeighborhoodRemoveUid");


app.Run();

internal record NeighborhoodReadDto
{
   public long Id { get; init; }
   public byte[] Version { get; init; } = [];
   public Guid Uid { get; init; } = Guid.Empty;
   public string Url { get; init; } = string.Empty;
   public string Name { get; init; } = string.Empty;
   public double AreaInSquareKilometers { get; init; }
}

internal static class NeighborhoodLimits
{
   public const int NameLengthMin = 1;
   public const int NameLengthMax = 50;
   public const int UrlLengthMin = 1;
   public const int UrlLengthMax = 100;
}

internal record NeighborhoodInsertDto
{
   [MinLength(NeighborhoodLimits.UrlLengthMin), MaxLength(NeighborhoodLimits.UrlLengthMax)]
   public string Url { get; init; } = string.Empty;
   [MinLength(NeighborhoodLimits.NameLengthMin), MaxLength(NeighborhoodLimits.NameLengthMax)]
   public string Name { get; init; } = string.Empty;
   [Range(0.1, double.MaxValue)]
   public double AreaInSquareKilometers { get; init; }
}

internal record NeighborhoodUpdateDto
{
   [MinLength(8), MaxLength(8)]
   public byte[] Version { get; init; } = [];
   [MinLength(NeighborhoodLimits.UrlLengthMin), MaxLength(NeighborhoodLimits.UrlLengthMax)]
   public string Url { get; init; } = string.Empty;
   [MinLength(NeighborhoodLimits.NameLengthMin), MaxLength(NeighborhoodLimits.NameLengthMax)]
   public string Name { get; init; } = string.Empty;
   [Range(0.1, double.MaxValue)]
   public double AreaInSquareKilometers { get; init; }
}