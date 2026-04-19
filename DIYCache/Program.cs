// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
Console.WriteLine("DIY Cache");

TimeSpan CacheEntryInvalidationTimeout = TimeSpan.FromMinutes(5);

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddSingleton<IDapperContext, DapperContext>();

// DIY Cache
builder.Services.AddSingleton<ConcurrentDictionary<string, CacheItem<NeighborhoodDto>>>();
// This would be really bad 
//builder.Services.AddSingleton<Dictionary<string, CacheItem<NeighborhoodDto>>>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
   app.MapOpenApi();
}

app.UseHttpsRedirection();


app.MapGet(pattern: "/Neighborhoods/{name}", async (string name, IDapperContext dapperContext, ConcurrentDictionary<string, CacheItem<NeighborhoodDto>> cache) =>
{
   if (cache.TryGetValue(name.ToLowerInvariant(), out var cacheItem) && cacheItem.ExpiresAt > DateTimeOffset.UtcNow)
   {
      return Results.Ok(cacheItem.Value);
   }

   using (var connection = dapperContext.ConnectionReadCreate())
   {
      var neighborhood = await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers FROM [Neighborhood] WHERE name = @Name", param: new { name }, commandType: CommandType.Text);
      if (neighborhood is null)
      {
         return Results.NotFound();
      }

      var item = new CacheItem<NeighborhoodDto>(neighborhood, DateTimeOffset.UtcNow.Add(CacheEntryInvalidationTimeout));

      cache.AddOrUpdate(name.ToLowerInvariant(), item, (_, _) => item);

      return Results.Ok(neighborhood);
   }
}).WithName("NeighborhoodLookup");


app.MapDelete("/Neighborhoods/{name}", (string name, ConcurrentDictionary<string, CacheItem<NeighborhoodDto>> cache) =>
{
   cache.TryRemove(name.ToLowerInvariant(), out _);

   return Results.NoContent();
}).WithName("NeighborhoodPurge");



app.Run();

internal sealed record CacheItem<T>(
    T Value,
    DateTimeOffset ExpiresAt
);


internal record NeighborhoodDto
{
   public long Id { get; init; }
   public byte[] Version { get; init; } = [];
   public Guid Uid { get; init; } = Guid.Empty;
   public string Url { get; init; } = string.Empty;
   public string Name { get; init; } = string.Empty;
   public float AreaInSquareKilometers { get; init; }
}