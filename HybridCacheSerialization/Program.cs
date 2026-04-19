// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
using MessagePack;

Console.WriteLine("Hybrid Cache Serialisation");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IDapperContext, DapperContext>();

builder.Services.AddHybridCache(options =>
{
   options.DefaultEntryOptions = new HybridCacheEntryOptions
   {
      Expiration = TimeSpan.FromMinutes(30),
      LocalCacheExpiration = TimeSpan.FromMinutes(5),
      //Flags = HybridCacheEntryFlags.DisableLocalCache, HybridCacheEntryFlags.DisableDistributedCache, HybridCacheEntryFlags.DisableCaching, HybridCacheEntryFlags.DisableLogging, HybridCacheEntryFlags.DisableStatistics
   };
}).AddSerializer<NeighborhoodDto, MessagePackHybridCacheSerializer<NeighborhoodDto>>();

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

app.MapGet(pattern: "/Neighborhoods/", async (IDapperContext dapperContext, HybridCache hybridCache, CancellationToken ct) =>
{
   List<string> tags = ["Neighborhoods"];

   return Results.Ok(await hybridCache.GetOrCreateAsync("Neighborhoods", async entry =>
   {
      using (var connection = dapperContext.ConnectionReadCreate())
      {
         return await connection.QueryWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood]", commandType: CommandType.Text);
      }
   }, tags:tags, cancellationToken: ct));
}).WithName("NeighborhoodList");


app.MapGet(pattern: "/Neighborhoods/{name}", async (string name, IDapperContext dapperContext, HybridCache hybridCache, CancellationToken ct) =>
{
   List<string> tags = [$"Neighborhood-{name.ToLowerInvariant()}"];

   var neighborhood = await hybridCache.GetOrCreateAsync<NeighborhoodDto>($"Neighborhood-{name.ToLowerInvariant()}", async entry =>
   {
      using (var connection = dapperContext.ConnectionReadCreate())
      {
         return await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood] WHERE name = @Name", param: new { name }, commandType: CommandType.Text);
      }
   }, tags: tags, cancellationToken: ct);

   if (neighborhood is null)
   {
      return Results.NotFound();
   }
   return Results.Ok(neighborhood);
}).WithName("NeighborhoodNameLookup");


app.MapDelete("/Neighborhoods/{name}", async (string name, HybridCache hybridCache, CancellationToken ct) =>
{
   await hybridCache.RemoveByTagAsync([$"Neighborhood-{name.ToLowerInvariant()}", "Neighborhoods"], ct);

   return Results.NoContent();
}).WithName("NeighborhoodNameRemove");


app.Run();


[MessagePackObject]
public sealed record NeighborhoodDto
{
   [Key(0)]
   public long Id { get; init; }
   [Key(1)]
   public required byte[] Version { get; init; }
   [Key(2)]
   public Guid Uid { get; init; }
   [Key(3)]
   public required string Url { get; init; }
   [Key(4)]
   public required string Name { get; init; }
}

public sealed class MessagePackHybridCacheSerializer<T> : IHybridCacheSerializer<T>
{
   private static readonly MessagePackSerializerOptions Options =
       MessagePackSerializerOptions.Standard
           .WithCompression(MessagePackCompression.Lz4BlockArray);

   public void Serialize(T value, IBufferWriter<byte> target)
   {
      MessagePackSerializer.Serialize(target, value, Options);
   }

   public T Deserialize(ReadOnlySequence<byte> source)
   {
      return MessagePackSerializer.Deserialize<T>(source, Options)!;
   }
}
