// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
using Azure;
using Microsoft.AspNetCore.ResponseCaching;

Console.WriteLine("Response Cache");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddResponseCaching();

builder.Services.AddSingleton<IDapperContext, DapperContext>();

var app = builder.Build();

app.UseHttpsRedirection(); 

app.UseResponseCaching();

if (app.Environment.IsDevelopment())
{
   app.MapOpenApi();
}

app.MapGet(pattern: "/Neighborhood", async (HttpResponse response, IDapperContext dapperContext) =>
{
   response.GetTypedHeaders().CacheControl =
       new CacheControlHeaderValue
       {
          Public = true,
          MaxAge = TimeSpan.FromSeconds(90)
       };
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      return Results.Ok(await connection.QueryWithRetryAsync<NeighborhoodDto>(sql: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood]", commandType: CommandType.Text));
   }
}).WithName("Neighborhoods");


app.MapGet("/NeighborhoodVaryByHeader",
    async (HttpResponse response, IDapperContext dapperContext) =>
    {
       response.GetTypedHeaders().CacheControl =
           new CacheControlHeaderValue
           {
              Public = true,
              MaxAge = TimeSpan.FromSeconds(60)
           };

       response.Headers.Vary = "UserID";

       using (var connection = dapperContext.ConnectionReadCreate())
       {
          return Results.Ok(await connection.QueryWithRetryAsync<NeighborhoodDto>("SELECT Id, Uid, Version, Url, Name FROM [Neighborhood]", CommandType.Text));
       }
    }).WithName("NeighborhoodsVaryByHeader");


app.MapGet("/NeighborhoodVaryByQuery/",
    async (HttpContext httpContext, HttpResponse response, string name, IDapperContext dapperContext) =>
    {
       var cachingFeature = httpContext.Features.Get<IResponseCachingFeature>();
       if (cachingFeature != null)
       {
          cachingFeature.VaryByQueryKeys = ["name"];
       }

       response.GetTypedHeaders().CacheControl = new CacheControlHeaderValue
       {
          Public = true,
          MaxAge = TimeSpan.FromSeconds(30)
       };
       using (var connection = dapperContext.ConnectionReadCreate())
       {
          return Results.Ok(await connection.QueryWithRetryAsync<NeighborhoodDto>("SELECT Id, Uid, Version, Url, Name FROM [Neighborhood] WHERE Name=@name", param: new { name }, commandType: CommandType.Text));
       }
    }).WithName("NeighborhoodsVaryByQueryString");

app.Run();


internal record NeighborhoodDto
{
   public long Id { get; init; }
   public byte[] Version { get; init; } = [];
   public Guid Uid { get; init; } = Guid.Empty;
   public string Url { get; init; } = string.Empty;
   public string Name { get; init; } = string.Empty;

}