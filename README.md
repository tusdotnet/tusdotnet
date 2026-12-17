# tusdotnet

[![NuGet](https://img.shields.io/nuget/v/tusdotnet.svg?color=blue&style=popout-square)](https://www.nuget.org/packages/tusdotnet) [![NuGet](https://img.shields.io/nuget/dt/tusdotnet.svg?color=blue&style=popout-square)](https://www.nuget.org/packages/tusdotnet) [![codecov](https://img.shields.io/codecov/c/github/tusdotnet/tusdotnet.svg?color=blue&style=popout-square)](https://codecov.io/gh/tusdotnet/tusdotnet)

>"Our aim is to solve the problem of unreliable file uploads once and for all. tus is a new open protocol for resumable uploads built on HTTP. It offers simple, cheap and reusable stacks for clients and servers. It supports any language, any platform and any network." - https://tus.io

tusdotnet is a .NET server implementation of the tus.io protocol that runs on .NET Framework, .NET Standard, .NET 6 and later.

## Features

* Runs on .NET Framework, .NET Standard 1.3+ and .NET 6+ using OWIN or ASP.NET Core
* Full support for tus 1.0.0 including all major extensions (checksum, checksum-trailers, concatenation, creation, creation-with-upload, upload-defer-length, expiration and termination)
* Experimental support for IETF's [Resumable Uploads For Http](https://datatracker.ietf.org/doc/draft-ietf-httpbis-resumable-upload/) (see branch [POC/tus2](https://github.com/tusdotnet/tusdotnet/tree/POC/tus2))
* Fast and reliable
* Easy to configure
* Customizable data storage (see [Storage](#storage))
* MIT licensed

## Getting started

```
dotnet add package tusdotnet
```

```csharp
using tusdotnet;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapTus("/files", async httpContext => new()
{
    // This method is called on each request so different configurations can be returned per user, domain, path etc.
    // Return null to disable tusdotnet for the current request.

    // Where to store data?
    Store = new tusdotnet.Stores.TusDiskStore(@"C:\tusfiles\"),
    Events = new()
    {
        // What to do when the file is completely uploaded?
        OnFileCompleteAsync = async eventContext =>
        {
            var file = await eventContext.GetFileAsync();

            await QueueForProcessing(file);
        }
    }
});
```

Depending on your infrastructure you might also need to [configure Kestrel](https://github.com/tusdotnet/tusdotnet/wiki/Configure-Kestrel), [IIS](https://github.com/tusdotnet/tusdotnet/wiki/Configure-IIS) or [other reverse proxies](https://github.com/tusdotnet/tusdotnet/wiki/Configure-other-reverse-proxies).

## Using tusdotnet from your own endpoints

Instead of `UseTus` or `MapTus` the tus protocol can be handled directly from your own controller
or minimal API endpoint using `ITusProtocolHandler` (.NET Core 3.1 and later):

```csharp
using tusdotnet;
using tusdotnet.Extensions;
using tusdotnet.Interfaces;
using tusdotnet.Models;

builder.Services
    .AddTus()
    .WithConfiguration(provider => new DefaultTusConfiguration
    {
        // The configuration is created once per scope so scoped services can be resolved here.
        Store = provider.GetRequiredService<ITusStore>(),
    });

// Describes the base path of the endpoint and can be registered in DI or created inline.
builder.Services.AddSingleton(new TusEndpointConfiguration("/files"));
```

`HandleAsync` returns a `TusHandleRequestResult` describing the response. Convert it to the
response type of your integration using `ToResult()` (minimal APIs, .NET 6 and later) or
`ToActionResult()` (MVC):

```csharp
// Minimal API
app.MapMethods("/files/{fileId?}", new[] { "POST", "PATCH", "HEAD", "DELETE", "OPTIONS" },
    async (HttpContext context, ITusProtocolHandler handler, TusEndpointConfiguration endpoint) =>
    {
        var result = await handler.HandleAsync(context, endpoint);
        return result.ToResult();
    });
```

```csharp
// MVC controller
[ApiController]
[Route("files/{fileId?}")]
public class TusController : ControllerBase
{
    private readonly ITusProtocolHandler _handler;
    private readonly TusEndpointConfiguration _endpoint;

    public TusController(ITusProtocolHandler handler, TusEndpointConfiguration endpoint)
    {
        _handler = handler;
        _endpoint = endpoint;
    }

    [AcceptVerbs("POST", "PATCH", "HEAD", "DELETE", "OPTIONS")]
    public async Task<IActionResult> Handle(string fileId)
    {
        var result = await _handler.HandleAsync(HttpContext, _endpoint);
        return result.ToActionResult();
    }
}
```

The `TusEndpointConfiguration` describes the base path of the endpoint. The url path in
`DefaultTusConfiguration` is not used by `ITusProtocolHandler`. Requests that are not valid tus
requests are returned with `IsHandled` set to `false` and are answered with 404 Not Found when
written to the response.

More options, events and [middleware usage](https://github.com/tusdotnet/tusdotnet/wiki/Configure-tusdotnet#endpoint-routing-or-middleware) are available on the [wiki](https://github.com/tusdotnet/tusdotnet/wiki/Configure-tusdotnet).

## Storage

| Store | Type | Description |
|-------|------|-------------|
| [TusDiskStore](https://github.com/tusdotnet/tusdotnet/wiki/Configure-tusdiskstore) | Built-in | Saves files to a local directory |
| [Xtensible.TusDotNet.Azure](https://github.com/giometrix/Xtensible.TusDotNet.Azure) | Community | Azure Blob Storage |
| [tusdotnet.Storage.S3](https://github.com/bechtleav360/tusdotnet.Storage.S3) | Community | S3-compatible storage (AWS S3, MinIO, Cloudflare R2, etc.) |

You can also [write your own store](https://github.com/tusdotnet/tusdotnet/wiki/Custom-data-store).

## Try it out

Clone the repo and run one of the [test sites](https://github.com/tusdotnet/tusdotnet/tree/master/Source/TestSites). They each launch a small site running tusdotnet and the [official JS client](https://github.com/tus/tus-js-client) so that you can test the protocol on your own machine.

## Clients

[tus.io](https://tus.io/implementations.html) keeps a list of clients for a number of different platforms (Android, Java, JS, iOS etc). tusdotnet should work with all of them as long as they support version 1.0.0 of the protocol.

## License

This project is licensed under the MIT license, see [LICENSE](LICENSE).
