// Copyright (c) March 2026, devMobile Software
//
// http://www.apache.org/licenses/LICENSE-2.0
//
Console.WriteLine("HTTP GET HEAD Cache");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();              

builder.Services.AddSingleton<IDapperContext, DapperContext>();

var app = builder.Build();

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
   app.MapOpenApi();
}

app.MapGet(pattern: "Neighborhood", async ([FromServices] IDapperContext dapperContext) =>
{
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      var neighborhoods = await connection.QueryWithRetryAsync<NeighborhoodDto>(sql:
         "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers " +
         "FROM [Neighborhood]",
         commandType: CommandType.Text);

      return Results.Ok(neighborhoods);
   }
}).WithName("Neighborhoods");


app.MapGet(pattern: "Neighborhood/{name}", async (string name, [FromServices] IDapperContext dapperContext) =>
{
   using (var connection = dapperContext.ConnectionReadCreate())
   {
      var neighborhood = await connection.QuerySingleOrDefaultWithRetryAsync<NeighborhoodDto>(sql: 
         "SELECT Id, Uid, Version, Url, Name, AreaInSquareKilometers " +
         "FROM [Neighborhood] " +
         "WHERE name = @Name", param: new { name }, commandType: CommandType.Text);
      if (neighborhood == default)
      {
         return Results.NotFound();
      }

      return Results.Ok(neighborhood);
   }
}).WithName("NeighborhoodNameLookup");


app.MapMethods("Neighborhood/{name}", [HttpMethods.Head], async (string name, [FromHeader(Name = "ETag")] string eTag, [FromServices] IDapperContext dapperContext) =>
{
   byte[] eTagVersion = new byte[8];
   byte[] dbVersion;

   if (!Convert.TryFromBase64String(eTag, eTagVersion, out _))
   {
      return Results.BadRequest("eTag invalid format");
   }

   using (var connection = dapperContext.ConnectionReadCreate())
   {
      dbVersion = await connection.ExecuteScalarWithRetryAsync<byte[]>(sql: 
         "SELECT Version FROM [Neighborhood] " +
         "WHERE name = @Name", param: new { name }, commandType: CommandType.Text);
   }

   if (eTagVersion.SequenceEqual(dbVersion))
   {
      return Results.StatusCode(StatusCodes.Status304NotModified);
   }

   return Results.Ok();
}).WithName("NeighborhoodNameHead");


app.MapPut("Neighborhood/{name}", async (string name, [FromHeader(Name = "ETag")] string eTag, [FromBody]NeighborHoodAreaUpdateDto neighborHoodArea, [FromServices] IDapperContext dapperContext) =>
{
   byte[] eTagVersion = new byte[8];

   if (!Convert.TryFromBase64String(eTag, eTagVersion, out _))
   {
      return Results.BadRequest("eTag invalid format");
   }

   using (var connection = dapperContext.ConnectionWriteCreate())
   {
      int count = await connection.ExecuteWithRetryAsync(sql:
         "UPDATE [Neighborhood] " +
         "SET AreaInSquareKilometers = @AreaInSquareKilometers " +
         "WHERE name = @Name AND Version = @eTagVersion", 
         param: new { name, eTagVersion, neighborHoodArea.AreaInSquareKilometers}, commandType: CommandType.Text);
      if ( count != 1)
      {    
         return Results.Conflict("Version mismatch");
      }
   }

   return Results.NoContent();
}).WithName("NeighborhoodUpdate");


app.Run();


internal record NeighborhoodDto
{
   public ulong Id { get; init; }
   public byte[] Version { get; init; } = [];
   public Guid Uid { get; init; } = Guid.Empty;
   public string Url { get; init; } = string.Empty;
   public string Name { get; init; } = string.Empty;
   public float AreaInSquareKilometers { get; init; }
}


public class NeighborHoodAreaUpdateDto
{
   public float AreaInSquareKilometers { get; set; }
}
