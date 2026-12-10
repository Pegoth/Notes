using Aspire.Hosting.JavaScript;

var builder = DistributedApplication.CreateBuilder(args);

var server = builder.AddDotnetProject("server", "../Notes.API/Notes.API.csproj")
                    .WithHttpsEndpoint(9852)
                    .WithHttpEndpoint(9851)
                    .WithExternalHttpEndpoints();

var webfrontend = builder.AddViteApp("webfrontend", "../Notes.Client")
                         .WithBun(false)
                         .WithHttpEndpoint(9853)
                         .WithReference(server)
                         .WaitFor(server);

// AddViteApp creates an npm installer by default, and WithBun(false) leaves it in place (never started), so remove it
foreach (var installer in webfrontend.Resource.Annotations.OfType<JavaScriptPackageInstallerAnnotation>().ToList())
{
    builder.Resources.Remove(installer.Resource);
    webfrontend.Resource.Annotations.Remove(installer);
}

server.PublishWithContainerFiles(webfrontend, "wwwroot");

builder.Build().Run();