// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
using StackExchange.Redis;

TimeSpan TTLDefault = new(0, 0, 30);

Console.WriteLine("Redis Cache");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddSingleton<IDapperContext, DapperContext>();

string? redisConnectionString = builder.Configuration.GetConnectionString("Redis") ?? throw new InvalidOperationException("Connection string 'Redis' is not configured.");

builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnectionString));

var app = builder.Build();

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
   app.MapOpenApi();
}


app.MapGet(pattern: "/Neighborhood", async (IDapperContext dapperContext, IConnectionMultiplexer redisConnection, CancellationToken ct) =>
{
   string key = "Neighborhoods";

   var cache = redisConnection.GetDatabase();

   RedisValue cached = await cache.StringGetAsync(key);

   ct.ThrowIfCancellationRequested();

   if (cached.HasValue)
   {
      List<NeighborhoodDto>? result = JsonSerializer.Deserialize(cached.ToString()!, NeighborhoodJsonContext.Default.ListNeighborhoodDto);

      return Results.Ok(result);
   }

   List<NeighborhoodDto> neighborHoods;

   using (var dbConnection = dapperContext.ConnectionReadCreate())
   {
      neighborHoods = [.. (await dbConnection.QueryWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood]", commandType: CommandType.Text))];
   }

   await cache.StringSetAsync(key, JsonSerializer.Serialize(neighborHoods, NeighborhoodJsonContext.Default.ListNeighborhoodDto), TTLDefault);

   return Results.Ok(neighborHoods);
}).WithName("NeighborhoodList");


app.MapGet(pattern: "/Neighborhood/{name}", async (string name, IDapperContext dapperContext, IConnectionMultiplexer redisConnection, CancellationToken ct) =>
{
   // cache key is lowercased
   string key = $"Neighborhood-{name.ToLowerInvariant()}";

   var cache = redisConnection.GetDatabase();

   RedisValue cached = await cache.StringGetAsync(key);
   ct.ThrowIfCancellationRequested();

   if (cached.HasValue)
   {
      return Results.Ok(JsonSerializer.Deserialize(cached.ToString()!, NeighborhoodJsonContext.Default.NeighborhoodDto));
   }

   NeighborhoodDto? neighborHood;

   using (var dbConnection = dapperContext.ConnectionReadCreate())
   {
      neighborHood = await dbConnection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood] WHERE name = @name", param: new { name }, commandType: CommandType.Text);
   }

   if (neighborHood is null)
   {
      return Results.NotFound();
   }

   await cache.StringSetAsync(key, JsonSerializer.Serialize(neighborHood, NeighborhoodJsonContext.Default.NeighborhoodDto), TTLDefault);

   return Results.Ok(neighborHood);
}).WithName("NeighborhoodNameLookup");


app.MapDelete("/Neighborhood", async (IConnectionMultiplexer redisConnection) =>
{
   var cache = redisConnection.GetDatabase();

   await cache.KeyDeleteAsync("Neighborhoods");

   return Results.NoContent();
}).WithName("Neighborhoods");


app.MapDelete("/Neighborhood/{name}", async (string name, IConnectionMultiplexer redisConnection) =>
{
   var cache = redisConnection.GetDatabase();

   await cache.KeyDeleteAsync(["Neighborhoods", $"Neighborhood-{name.ToLowerInvariant()}"]);

   return Results.NoContent();
}).WithName("NeighborhoodNameRemove");



app.Run();


[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(NeighborhoodDto))]
[JsonSerializable(typeof(List<NeighborhoodDto>))]
internal partial class NeighborhoodJsonContext : JsonSerializerContext { }


internal record NeighborhoodDto
{
   public long Id { get; init; }
   public byte[] Version { get; init; } = [];
   public Guid Uid { get; init; } = Guid.Empty;
   public string Url { get; init; } = string.Empty;
   public string Name { get; init; } = string.Empty;
}