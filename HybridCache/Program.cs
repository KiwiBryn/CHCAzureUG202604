// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
Console.WriteLine("Hybrid Cache");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();  

builder.Services.AddSingleton<IDapperContext, DapperContext>();

builder.Services.AddHybridCache(options =>
{
   options.DefaultEntryOptions = new HybridCacheEntryOptions
   {
      Expiration = TimeSpan.FromMinutes(30),
      LocalCacheExpiration = TimeSpan.FromMinutes(5),
      //Flags = HybridCacheEntryFlags.DisableLocalCache | HybridCacheEntryFlags.DisableDistributedCache
   };
});

string? redisConnectionString = builder.Configuration.GetConnectionString("RedisConnectionString");
if (!string.IsNullOrEmpty(redisConnectionString))
{
   builder.Services.AddStackExchangeRedisCache(options =>
   {
      options.Configuration = redisConnectionString;
   });
}

var app = builder.Build();

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
   app.UseDeveloperExceptionPage();
   app.MapOpenApi();
}


app.MapGet(pattern: "/Neighborhoods/", async (IDapperContext dapperContext, HybridCache hybridCache, CancellationToken ct) =>
{
   return Results.Ok(await hybridCache.GetOrCreateAsync<List<NeighborhoodDto>>("Neighborhoods", async entry =>
   {
      using (var connection = dapperContext.ConnectionReadCreate())
      {
         return [.. await connection.QueryWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers FROM [Neighborhood]", commandType: CommandType.Text)];
      }
   }, tags:["Neighborhoods"], cancellationToken:ct));
}).WithName("NeighborhoodList");


app.MapGet(pattern: "/Neighborhoods/{name}", async (string name, IDapperContext dapperContext, HybridCache hybridCache, CancellationToken ct) =>
{
   List<string> tags = [$"Neighborhood-{name.ToLowerInvariant()}"];

   var neighborhood = await hybridCache.GetOrCreateAsync<NeighborhoodDto>($"Neighborhood-{name.ToLowerInvariant()}", async entry =>
   {
      using (var connection = dapperContext.ConnectionReadCreate())
      {
         return await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers FROM [Neighborhood] WHERE name = @Name", param: new { name }, commandType: CommandType.Text);
      }
   }, tags:tags, cancellationToken:ct);

   if (neighborhood is null)
   {
      return Results.NotFound();
   }
   return Results.Ok(neighborhood);
}).WithName("NeighborhoodNameLookup");


app.MapDelete("/Neighborhoods/{name}", async (string name, HybridCache hybridCache, CancellationToken ct) =>
{
   await hybridCache.RemoveByTagAsync(["Neighborhoods", $"Neighborhood-{name.ToLowerInvariant()}"], cancellationToken: ct);

   return Results.NoContent();
}).WithName("NeighborhoodNameRemove");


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