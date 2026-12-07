# Stratos .NET worker SDK

Original MIT code. References only Protocol/Abstractions/Sdk and the existing gRPC ASP.NET package, never SMS/Core or GPL code.

`WorkerHost.RunAsync(WorkerDefinition)` reads `STRATOS_PLUGIN_ENDPOINT` from the environment and the launch token from
the first line of standard input. It takes metadata-provider registrations with explicit supported kinds and optional
video enrichers. It validates advertisements, snapshots registrations, negotiates only implemented capabilities, delegates
admission to `WorkerSession`, and translates values with `MetadataMessages`. All calls carry the existing launch token;
only the endpoint supplied by the host is opened. Cancellation reaches the author's implementation. Provider exceptions
are logged to standard error for plugin diagnostics and become generic gRPC errors, with no private exception text in the
response. Invalid launch input writes its reason to standard error and exits with code 2. Invalid definitions throw
`ArgumentException`; cancellation of `RunAsync` throws `OperationCanceledException`. The library does not supply a
supervisor, sandbox or extra permissions.

The standalone dotnet-new template is in `templates/stratos-plugin-template`; the generated project references this package
by the version supplied by its author. Package publication is separate from this source change. A template-built worker is
validated with the existing external-worker conformance suite, not a weaker SDK-specific imitation of that suite.
