using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace ExecutionPlan.Core
{
    // The one way showplan text is opened: BOM and whitespace ahead of the declaration are skipped (clipboard, files
    // read as bytes), an XmlException or empty text becomes a FormatException. The parser and the XML panel stream
    // (CreateReader), the anonymizer needs the tree (Load)
    public static class ShowplanXml
    {
        // No whitespace or comment nodes. Over a TextReader the declared encoding is ignored, which matters for the "utf-16" SQL Server writes into UTF-8 files
        private static readonly XmlReaderSettings Settings = new XmlReaderSettings
        {
            IgnoreWhitespace = true, IgnoreComments = true, IgnoreProcessingInstructions = true,
            DtdProcessing = DtdProcessing.Prohibit, CloseInput = true // Its own StringReader or ReadAhead, never the caller's reader
        };

        // TrimStart only: trailing whitespace is legal, Trim would copy the whole string for nothing (48 MB for a 24 MB plan)
        public static XDocument Load(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml)) throw new FormatException("Plan XML is empty.");
            try { return XDocument.Parse(xml.TrimStart('﻿', ' ', '\t', '\r', '\n')); }
            catch (XmlException ex) { throw NotWellFormed(ex); }
        }

        // A streaming reader over the text (no tree); the text itself is the only copy there is
        public static XmlReader CreateReader(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml)) throw new FormatException("Plan XML is empty.");
            return XmlReader.Create(new StringReader(xml.TrimStart('﻿', ' ', '\t', '\r', '\n')), Settings);
        }

        // Streams straight from a TextReader: a 24 MB plan would be a 48 MB string on the large object heap. BOM and
        // whitespace are skipped through Peek; a reader without it (only StreamReader and StringReader have it, the
        // base class answers -1) is read whole, without the saving
        public static XmlReader CreateReader(TextReader reader)
        {
            reader = SkipLeadingNoise(reader, out var fromString);
            return fromString != null ? CreateReader(fromString) : XmlReader.Create(new ReadAhead(reader), Settings);
        }

        // Root element's name, null when not XML. Only the start is read: a pasted or dropped text is checked before a tab is made
        public static string RootOf(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml)) return null;
            try
            {
                // A leading BOM and whitespace are skipped, not trimmed off a copy of the whole text
                using (var reader = CreateReader(new StringReader(xml)))
                    return reader.MoveToContent() == XmlNodeType.Element ? reader.LocalName : null;
            }
            catch (Exception ex) when (ex is XmlException || ex is FormatException) { return null; }
        }

        // Skips BOM and whitespace; a reader without Peek support comes back as its whole text in text
        private static TextReader SkipLeadingNoise(TextReader reader, out string text)
        {
            if (reader == null) throw new ArgumentNullException(nameof(reader));
            text = null;
            int c;
            while ((c = reader.Peek()) == 0xFEFF || c == ' ' || c == '\t' || c == '\r' || c == '\n') reader.Read();
            if (c == -1)
            {
                // -1 is also what a reader without Peek support says on a full stream: one Read tells the two apart
                var first = reader.Read();
                if (first == -1) throw new FormatException("Plan XML is empty.");
                text = (char)first + reader.ReadToEnd();
            }
            return reader;
        }

        // Merges several ShowPlanXML documents into one by concatenating their batches. StatementIds are renumbered
        public static string Merge(IList<string> docs)
        {
            var ns = PlanParser.Ns;
            var first = XDocument.Parse(docs[0]);
            var seq = first.Root?.Element(ns + "BatchSequence");
            if (seq == null) return docs[0];

            foreach (var other in docs.Skip(1))
            {
                var otherSeq = XDocument.Parse(other).Root?.Element(ns + "BatchSequence");
                if (otherSeq != null) seq.Add(otherSeq.Elements());
            }

            var id = 0;
            foreach (var el in first.Descendants().Where(e => e.Attribute("StatementId") != null))
                el.SetAttributeValue("StatementId", ++id);

            // Not indented: a deep plan would be mostly spaces, 28 times as long
            return first.Declaration + Environment.NewLine + first.ToString(SaveOptions.DisableFormatting);
        }

        public static FormatException NotWellFormed(XmlException ex) => new FormatException("Not well-formed XML: " + ex.Message, ex);
    }
}
