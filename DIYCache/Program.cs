// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
Console.WriteLine("DIY Cache");

var builder = WebApplication.CreateBuilder(args);

var cacheEntryInvalidationTimeout = builder.Configuration.GetValue<TimeSpan>("Cache:EntryInvalidationTimeout");

static string CacheKey(string name) => name.ToLowerInvariant();

builder.Services.AddSingleton<IDapperContext, DapperContext>();

// DIY Cache
builder.Services.AddSingleton<ConcurrentDictionary<string, CacheItem<NeighborhoodDto>>>();
// This would be really bad 
//builder.Services.AddSingleton<Dictionary<string, CacheItem<NeighborhoodDto>>>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
   app.UseDeveloperExceptionPage();
}

app.UseHttpsRedirection();


app.MapGet(pattern: "/Neighborhoods/{name}", async Task<Results<Ok<NeighborhoodDto>, NotFound>> (string name, IDapperContext dapperContext, ConcurrentDictionary<string, CacheItem<NeighborhoodDto>> cache, CancellationToken cancellationToken) =>
{
   if (cache.TryGetValue(CacheKey(name), out var cacheItem) && cacheItem.ExpiresAt > DateTimeOffset.UtcNow)
   {
      return TypedResults.Ok(cacheItem.Value);
   }

   using (var connection = dapperContext.ConnectionReadCreate())
   {
      var neighborhood = await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(new CommandDefinition("SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers FROM [Neighborhood] WHERE name = @Name", parameters: new { name }, cancellationToken: cancellationToken));
      if (neighborhood is null)
      {
         return TypedResults.NotFound();
      }

      var item = new CacheItem<NeighborhoodDto>(neighborhood, DateTimeOffset.UtcNow.Add(cacheEntryInvalidationTimeout));

      cache.AddOrUpdate(CacheKey(name), item, (_, _) => item);

      return TypedResults.Ok(neighborhood);
   }
}).WithName("NeighborhoodLookup");


app.MapDelete("/Neighborhoods/{name}", (string name, ConcurrentDictionary<string, CacheItem<NeighborhoodDto>> cache) =>
{
   cache.TryRemove(CacheKey(name), out _);

   return TypedResults.NoContent();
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