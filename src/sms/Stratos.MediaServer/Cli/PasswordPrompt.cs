// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;

namespace Stratos.MediaServer.Cli;

/// <summary>Reads a new password for the command line without echoing it and without taking it from an argument.</summary>
internal static class PasswordPrompt
{
    /// <summary>Reads the password twice from the terminal. Nothing typed appears on the screen.</summary>
    /// <param name="prompt">Where the questions go.</param>
    /// <returns>The password, or <c>null</c> when the two entries differ or the input ended.</returns>
    /// <param name="noun">What is asked for ("password", "passphrase").</param>
    public static string? ReadConfirmed(TextWriter prompt, string noun = "password")
    {
        var first = ReadHidden(prompt, $"New {noun}: ");
        var second = ReadHidden(prompt, "Repeat it: ");
        return first is not null && string.Equals(first, second, StringComparison.Ordinal) ? first : null;
    }

    /// <summary>Reads one password from the first line of a stream (a pipe), for scripts and <c>docker exec -i</c>.</summary>
    /// <param name="input">The stream.</param>
    /// <returns>The line without its line ending, or <c>null</c> when the stream is empty.</returns>
    public static string? ReadLine(TextReader input) => input.ReadLine();

    private static string? ReadHidden(TextWriter prompt, string question)
    {
        prompt.Write(question);
        prompt.Flush();
        var password = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    prompt.WriteLine();
                    return password.ToString();
                case ConsoleKey.Backspace when password.Length > 0:
                    password.Length--;
                    break;
                case ConsoleKey.Escape:
                    prompt.WriteLine();
                    return null;
                default:
                    if (!char.IsControl(key.KeyChar))
                    {
                        password.Append(key.KeyChar);
                    }

                    break;
            }
        }
    }
}
