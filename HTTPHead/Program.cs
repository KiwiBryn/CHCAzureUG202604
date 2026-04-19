// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
Console.WriteLine("HTTP GET HEAD Cache");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();

builder.Services.AddOpenApi();              

builder.Services.AddSingleton<IDapperContext, DapperContext>();

var app = builder.Build();

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
   app.UseDeveloperExceptionPage();
   app.MapOpenApi();
}


app.MapGet(pattern: "/Neighborhoods/", static async (HttpResponse response, IDapperContext dapperContext) =>
{
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      var neighborhoods = await connection.QueryWithRetryAsync<NeighborhoodDto>(sql:
         "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers " +
         "FROM [Neighborhood]",
         commandType: CommandType.Text);

      if (neighborhoods.Any())
      {
         var dbVersion = await connection.ExecuteScalarWithRetryAsync<byte[]>(sql:
            "SELECT MAX(Version) FROM [Neighborhood]",
            commandType: CommandType.Text);

         response.Headers.ETag = Convert.ToBase64String(dbVersion);
      }

      return Results.Ok(neighborhoods);
   }
}).WithName("Neighborhoods");

app.MapMethods("/Neighborhoods/", [HttpMethods.Head], static async ([FromHeader(Name = "ETag")] string? eTag, IDapperContext dapperContext) =>
{
   byte[] eTagVersion = new byte[8];
   byte[] dbVersion;

   if ((eTag is null) || (!Convert.TryFromBase64String(eTag, eTagVersion, out _)))
   {
      return Results.BadRequest("eTag invalid format");
   }

   using (var connection = dapperContext.ConnectionReadCreate())
   {
      dbVersion = await connection.ExecuteScalarWithRetryAsync<byte[]>(sql:
         "SELECT MAX(Version) FROM [Neighborhood]",
         commandType: CommandType.Text);
   }
   return eTagVersion.SequenceEqual(dbVersion) ? Results.StatusCode(StatusCodes.Status304NotModified) : Results.Ok();
}).WithName("NeighborhoodsHead");


app.MapGet(pattern: "/Neighborhoods/{name}", static async (HttpResponse response, string name, IDapperContext dapperContext) =>
{
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      var neighborhood = await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(sql: 
         "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers " +
         "FROM [Neighborhood] " +
         "WHERE name = @Name", param: new { name }, commandType: CommandType.Text);
      if (neighborhood is null)
      {
         return Results.NotFound();
      }

      response.Headers.ETag = Convert.ToBase64String(neighborhood.Version);

      return Results.Ok(neighborhood);
   }
}).WithName("NeighborhoodNameLookup");

app.MapMethods("/Neighborhoods/{name}", [HttpMethods.Head], static async (string name, [FromHeader(Name = "ETag")] string? eTag, IDapperContext dapperContext) =>
{
   byte[] eTagVersion = new byte[8];
   byte[] dbVersion;

   if ((eTag is null) || (!Convert.TryFromBase64String(eTag, eTagVersion, out _)))
   {
      return Results.BadRequest("eTag invalid format");
   }

   using (var connection = dapperContext.ConnectionReadCreate())
   {
      dbVersion = await connection.ExecuteScalarWithRetryAsync<byte[]>(sql: 
         "SELECT Version FROM [Neighborhood] " +
         "WHERE name = @Name", param: new { name }, commandType: CommandType.Text);
   }

   return eTagVersion.SequenceEqual(dbVersion)? Results.StatusCode(StatusCodes.Status304NotModified) : Results.Ok();
}).WithName("NeighborhoodNameHead");


app.MapPut("/Neighborhoods/{name}", static async (string name, [FromHeader(Name = "ETag")] string? eTag, [FromBody]NeighborHoodAreaUpdateDto neighborHoodArea, IDapperContext dapperContext) =>
{
   byte[] eTagVersion = new byte[8];

   if ((eTag is null) || (!Convert.TryFromBase64String(eTag, eTagVersion, out _)))
   {
      return Results.BadRequest("eTag invalid format");
   }

   using (var connection = dapperContext.ConnectionWriteCreate())
   {
      int count = await connection.ExecuteWithRetryAsync(sql:
         "UPDATE [Neighborhood] " +
         "SET AreaInSquareKilometers = @AreaInSquareKilometers " +
         "WHERE name = @Name AND Version = @eTagVersion",
         param: new { name, eTagVersion, neighborHoodArea.AreaInSquareKilometers }, commandType: CommandType.Text);

      return (count != 1) ? Results.Conflict("Version mismatch") : Results.NoContent();
   }
}).WithName("NeighborhoodUpdate");


/*
{
"AreaInSquareKilometers":12345
}
{
"AreaInSquareKilometers":23456
}
{
"AreaInSquareKilometers":34567
}
*/



app.Run();


internal record NeighborhoodDto
{
   public long Id { get; init; }
   [JsonIgnore]
   public byte[] Version { get; init; } = [];
   public Guid Uid { get; init; } = Guid.Empty;
   public string Url { get; init; } = string.Empty;
   public string Name { get; init; } = string.Empty;
   public float AreaInSquareKilometers { get; init; }
}


internal class NeighborHoodAreaUpdateDto
{
   public float AreaInSquareKilometers { get; set; }
}
