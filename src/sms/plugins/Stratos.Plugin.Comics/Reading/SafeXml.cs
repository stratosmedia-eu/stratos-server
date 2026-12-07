// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Xml;
using System.Xml.Linq;

namespace Stratos.Plugin.Comics.Reading;

/// <summary>Loads XML from a comic file the hardened way: no DTD, no resolver, bounded size.</summary>
internal static class SafeXml
{
    /// <summary>Loads a document.</summary>
    /// <param name="stream">The document.</param>
    /// <param name="maxCharacters">The most characters the document may have.</param>
    /// <returns>The document, or <c>null</c> when it is not well-formed, has a DTD, or is too large.</returns>
    public static XDocument? TryLoad(Stream stream, long maxCharacters)
    {
        var settings = new XmlReaderSettings
        {
            // A DOCTYPE is refused outright: that closes external entities and entity expansion alike.
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 1024,
            MaxCharactersInDocument = maxCharacters,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
        };
        try
        {
            using var reader = XmlReader.Create(stream, settings);
            return XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException)
        {
            return null;
        }
    }
}
