// Copyright (c) April 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
//  Beware - App Service containers do not apply platform gzip
//
//  Must ensure header "Accept-Encoding: gzip" on request
//
//#define COMPRESSION_LEVEL
#define GZIP
//#define BROTLI
#if (GZIP || BROTLI) && COMPRESSION_LEVEL
   using System.IO.Compression;
#endif
using Microsoft.AspNetCore.ResponseCompression;

Console.WriteLine("Response Compression");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IDapperContext, DapperContext>();

#region Response Compression configuration
builder.Services.AddResponseCompression(o =>
{
#if GZIP
   o.Providers.Add<GzipCompressionProvider>(); // faster, widely supported
#endif
#if BROTLI
   o.Providers.Add<BrotliCompressionProvider>();// Brotli → better compression ratio, slower
#endif
   o.EnableForHttps = true; // Use with care, reflected secrets could be security issue
   o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(new[] { "application/json" });
});
#endregion

#region Compression level configuration
#if BROTLI && COMPRESSION_LEVEL
builder.Services.Configure<BrotliCompressionProviderOptions>(o =>
{
   o.Level = CompressionLevel.Fastest; // CompressionLevel.Fastest(lowest CPU, good for APIs), CompressionLevel.NoCompression, CompressionLevel.Optimal,CompressionLevel.SmallestSize
});
#endif

#if GZIP && COMPRESSION_LEVEL
builder.Services.Configure<GzipCompressionProviderOptions>(o =>
{
   o.Level = CompressionLevel.Fastest; // CompressionLevel.Fastest(lowest CPU, good for APIs), CompressionLevel.NoCompression, CompressionLevel.Optimal,CompressionLevel.SmallestSize
});
#endif
#endregion

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
   app.UseDeveloperExceptionPage();
}

app.UseResponseCompression();

app.UseHttpsRedirection();


app.MapGet(pattern: "/Neighborhoods/", async (IDapperContext dapperContext) =>
{
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      return Results.Ok(await connection.QueryWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, AreaInSquareKilometers, Name FROM [Neighborhood] ORDER BY Name", commandType: CommandType.Text));
   }
}).WithName("NeighborhoodList");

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
