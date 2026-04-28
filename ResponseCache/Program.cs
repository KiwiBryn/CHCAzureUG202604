// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
using Microsoft.AspNetCore.ResponseCaching;

Console.WriteLine("Response Cache");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddResponseCaching();

builder.Services.AddSingleton<IDapperContext, DapperContext>();

var app = builder.Build();

app.UseHttpsRedirection(); 

app.UseResponseCaching();

if (app.Environment.IsDevelopment())
{
   app.UseDeveloperExceptionPage();
}

app.MapGet(pattern: "/Neighborhoods/", async (HttpResponse response, IDapperContext dapperContext, CancellationToken cancellationToken) =>
{
   response.GetTypedHeaders().CacheControl =
       new CacheControlHeaderValue
       {
          Public = true,
          MaxAge = TimeSpan.FromSeconds(90)
       };
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      return Results.Ok(await connection.QueryWithRetryAsync<NeighborhoodDto>(new CommandDefinition(commandText: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood]", cancellationToken)));
   }
}).WithName("Neighborhoods");


app.MapGet("/Neighborhoods/VaryByHeader/",
    async (HttpResponse response, IDapperContext dapperContext, CancellationToken cancellationToken) =>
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
          return Results.Ok(await connection.QueryWithRetryAsync<NeighborhoodDto>(new CommandDefinition(commandText: "SELECT Id, Uid, Version, Url, Name FROM [Neighborhood]", cancellationToken)));
       }
    }).WithName("NeighborhoodsVaryByHeader");


app.MapGet("/Neighborhoods/VaryByQuery/",
    async (HttpContext httpContext, HttpResponse response, string name, IDapperContext dapperContext, CancellationToken cancellationToken) =>
    {
       var cachingFeature = httpContext.Features.Get<IResponseCachingFeature>();
       if (cachingFeature is not null)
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
          return Results.Ok(await connection.QueryWithRetryAsync<NeighborhoodDto>(new CommandDefinition(commandText: "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers FROM [Neighborhood]", parameters: new { name }, cancellationToken: cancellationToken)));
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
   public float AreaInSquareKilometers { get; init; }
}