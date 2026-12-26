using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

var builder = DistributedApplication.CreateBuilder(args);

var pgPassword = builder.AddParameter("pg-password", secret: true);

var postgres = builder.AddPostgres("postgres", password: pgPassword)
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent)
    .WithEndpoint("tcp", e =>
    {
        e.Port = 5432;
        e.IsProxied = false;
    })
    .WithPgAdmin(pgAdmin => pgAdmin
        .WithHostPort(5050)
        .WithLifetime(ContainerLifetime.Persistent));

var database = postgres.AddDatabase("K7");

var server = builder.AddDotnetProject("k7-server", "../../../Server/Web/K7.Server.Web.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WithEnvironment(context =>
    {
        context.EnvironmentVariables["Database__Provider"] = "Postgres";
        context.EnvironmentVariables["Database__UserID"] = postgres.Resource.UserNameParameter!;
        context.EnvironmentVariables["Database__Password"] = postgres.Resource.PasswordParameter!;
        context.EnvironmentVariables["Database__Server"] = postgres.Resource.PrimaryEndpoint.Property(EndpointProperty.Host)!;
        context.EnvironmentVariables["Database__Port"] = postgres.Resource.PrimaryEndpoint.Property(EndpointProperty.Port)!;
        context.EnvironmentVariables["Database__Name"] = database.Resource.DatabaseName!;
        context.EnvironmentVariables["ASPNETCORE_ENVIRONMENT"] = builder.Environment.EnvironmentName;
    });

builder.AddDotnetProject("k7-design-system", "../../../Clients/DesignSystem/K7.Clients.DesignSystem.csproj");

// The website: landing page and documentation, built again when a text changes.
builder.AddExecutable("k7-site", "dotnet", "../../../..", "run", "site/build.cs", "--", "--serve")
    .WithHttpEndpoint(port: 4177, env: "PORT");

builder.Build().Run();
