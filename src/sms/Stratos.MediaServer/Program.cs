// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer;
using Stratos.MediaServer.Cli;
using Stratos.MediaServer.Configuration;

// Stratos Media Server (SMS), headless. Everything the host is made of is in StratosHost.
if (HelpText.IsRequested(args))
{
    HelpText.Write(Console.Out);
    return 0;
}

// An admin command (ADM-01) runs in this process and ends; anything else starts the server.
if (CommandLine.IsCommand(args))
{
    return await CommandLine.RunAsync(args, Console.In, Console.Out, Console.Error, interactive: !Console.IsInputRedirected);
}

return await StratosHost.RunAsync(args, Console.Error);
