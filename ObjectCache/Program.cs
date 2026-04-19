// Copyright (c) April 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
using Microsoft.Extensions.Caching.Memory;

TimeSpan CacheRecordTimeout = TimeSpan.FromMinutes(5);
TimeSpan DatabaseMissTimeout = TimeSpan.FromMinutes(1);

Console.WriteLine("Object Cache");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IDapperContext, DapperContext>();

builder.Services.AddMemoryCache();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
   app.UseDeveloperExceptionPage();
}

app.UseHttpsRedirection();

app.MapGet(pattern: "Neighborhood/{name}", async (string name, IDapperContext dapperContext, IMemoryCache cache) =>
{
   var neighborhood = await cache.GetOrCreateAsync(name.ToLowerInvariant(), async entry =>
   {
      using (var connection = dapperContext.ConnectionReadCreate())
      {
         var neighborhood = await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers FROM [Neighborhood] WHERE name = @Name", param: new { name }, commandType: CommandType.Text);
         if (neighborhood == default)
         {
            entry.AbsoluteExpirationRelativeToNow = DatabaseMissTimeout;
            return null;
         }
         entry.AbsoluteExpirationRelativeToNow = CacheRecordTimeout;
         //entry.SlidingExpiration = CacheRecordTimeout;
         //entry.AbsoluteExpiration = DateTimeOffset.UtcNow.Add(CacheRecordTimeout);
         return neighborhood;
      }
   });
   return neighborhood == null ? Results.NotFound() : Results.Ok(neighborhood);
}).WithName("NeighborhoodLookup");


app.MapDelete("/Neighborhood/{name}", (string name, IMemoryCache cache) =>
{
   cache.Remove(name.ToLowerInvariant());

   return Results.NoContent();
}).WithName("NeighborhoodPurge");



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