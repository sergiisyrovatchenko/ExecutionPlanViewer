using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using ExecutionPlan.Core;

namespace ExecutionPlan.Viewer
{
    // Plan XML as the XML panel shows it, read-only and compact. An XDocument is an object per element and attribute
    // and a string per value (106 MB for a 24 MB plan: a million attributes); here they are rows of int arrays, a name or value a string kept once (100,000 distinct in that plan)
    // Elements are numbered in document order, so descendants are the numbers that follow. Text is kept per element: showplan has none beside child elements
    public sealed class XmlTree
    {
        #region Storage and loading

        private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

        // names: prefix, local name and namespace as the reader gave them
        private readonly string[] _prefixes, _localNames, _namespaces;
        private readonly string[] _values;
        // Per element; _attributeStart has one more entry, the end of the last element's attributes
        private readonly int[] _name, _parent, _firstChild, _nextSibling, _attributeStart;
        // Per attribute (name, value), in element order
        private readonly int[] _attributeName, _attributeValue;
        private readonly Dictionary<int, string> _text;

        private XmlTree(Builder b)
        {
            _prefixes = b.Prefixes.ToArray();
            _localNames = b.LocalNames.ToArray();
            _namespaces = b.Namespaces.ToArray();
            _values = b.Values.ToArray();
            _name = b.Name.ToArray();
            _parent = b.Parent.ToArray();
            _firstChild = b.FirstChild.ToArray();
            _nextSibling = b.NextSibling.ToArray();
            b.AttributeStart.Add(b.AttributeName.Count);
            _attributeStart = b.AttributeStart.ToArray();
            _attributeName = b.AttributeName.ToArray();
            _attributeValue = b.AttributeValue.ToArray();
            _text = b.Text;
        }

        public int Count => _name.Length;
        public Element Root => new Element(this, 0);

        // Tree of a showplan document straight from a reader (BOM and leading white space skipped:
        // ShowplanXml.CreateReader); malformed XML is a FormatException as the parser's
        public static XmlTree Load(TextReader text)
        {
            using (var reader = ShowplanXml.CreateReader(text))
            {
                try { return new Builder().Read(reader); }
                catch (XmlException ex) { throw ShowplanXml.NotWellFormed(ex); }
            }
        }

        #endregion

        #region Elements

        // One element of a tree: the tree and the element's number, equal when both are
        public readonly struct Element : IEquatable<Element>
        {
            public readonly XmlTree Tree;
            public readonly int Index;

            public Element(XmlTree tree, int index) { Tree = tree; Index = index; }

            public string LocalName => Tree._localNames[Tree._name[Index]];
            public Element? Parent => Tree._parent[Index] < 0 ? (Element?)null : new Element(Tree, Tree._parent[Index]);
            public bool HasElements => Tree._firstChild[Index] >= 0;
            // The element's own text, null for none
            public string Text => Tree._text != null && Tree._text.TryGetValue(Index, out var t) ? t : null;

            public int AttributeCount => Tree._attributeStart[Index + 1] - Tree._attributeStart[Index];
            public string AttributeLocalName(int i) => Tree._localNames[Tree._attributeName[Tree._attributeStart[Index] + i]];
            public string AttributeValue(int i) => Tree._values[Tree._attributeValue[Tree._attributeStart[Index] + i]];
            public bool IsNamespaceDeclaration(int i) => Tree._namespaces[Tree._attributeName[Tree._attributeStart[Index] + i]] == XmlnsNamespace;

            // The value of the attribute localName without a namespace, null when there is none
            public string Attribute(string localName)
            {
                for (int a = Tree._attributeStart[Index], end = Tree._attributeStart[Index + 1]; a < end; a++)
                {
                    var name = Tree._attributeName[a];
                    if (Tree._namespaces[name].Length == 0 && Tree._localNames[name] == localName) return Tree._values[Tree._attributeValue[a]];
                }
                return null;
            }

            public IEnumerable<Element> Elements()
            {
                for (var c = Tree._firstChild[Index]; c >= 0; c = Tree._nextSibling[c]) yield return new Element(Tree, c);
            }

            // The elements inside this one named localName, in document order
            public IEnumerable<Element> Descendants(string localName)
            {
                for (int e = Index + 1, end = SubtreeEnd; e < end; e++)
                    if (Tree._localNames[Tree._name[e]] == localName) yield return new Element(Tree, e);
            }

            // Number after the last descendant: the next sibling's, its own or the nearest ancestor's that has one
            public int SubtreeEnd
            {
                get
                {
                    for (var e = Index; e >= 0; e = Tree._parent[e])
                        if (Tree._nextSibling[e] >= 0) return Tree._nextSibling[e];
                    return Tree.Count;
                }
            }

            // Element with all inside it as indented XML, its namespace declared on it (as XElement.ToString writes it)
            public string ToXml()
            {
                var sb = new StringBuilder();
                using (var w = XmlWriter.Create(sb, new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true, ConformanceLevel = ConformanceLevel.Fragment }))
                {
                    var open = new Stack<int>();
                    for (int e = Index, end = SubtreeEnd; e < end; e++)
                    {
                        while (open.Count > 0 && open.Peek() != Tree._parent[e]) Close(w, open.Pop());
                        var name = Tree._name[e];
                        w.WriteStartElement(Tree._prefixes[name], Tree._localNames[name], Tree._namespaces[name]);
                        for (int a = Tree._attributeStart[e], aEnd = Tree._attributeStart[e + 1]; a < aEnd; a++)
                        {
                            var an = Tree._attributeName[a];
                            w.WriteAttributeString(Tree._prefixes[an], Tree._localNames[an], Tree._namespaces[an], Tree._values[Tree._attributeValue[a]]);
                        }
                        var text = new Element(Tree, e).Text;
                        if (text != null) w.WriteString(text);
                        open.Push(e);
                    }
                    while (open.Count > 0) Close(w, open.Pop());
                }
                return sb.ToString();
            }

            // An element with text (even empty) or children ends with its own tag, one without as <a />
            private void Close(XmlWriter w, int e)
            {
                if (new Element(Tree, e).Text != null) w.WriteFullEndElement();
                else w.WriteEndElement();
            }

            public bool Equals(Element other) => ReferenceEquals(Tree, other.Tree) && Index == other.Index;
            public override bool Equals(object obj) => obj is Element other && Equals(other);
            public override int GetHashCode() => Index;
            public static bool operator ==(Element a, Element b) => a.Equals(b);
            public static bool operator !=(Element a, Element b) => !a.Equals(b);
        }

        #endregion

        #region Builder

        // The arrays as they grow while the document is read
        private sealed class Builder
        {
            public readonly List<string> Prefixes = new List<string>(), LocalNames = new List<string>(), Namespaces = new List<string>(), Values = new List<string>();
            public readonly List<int> Name = new List<int>(), Parent = new List<int>(), FirstChild = new List<int>(), NextSibling = new List<int>(), AttributeStart = new List<int>();
            public readonly List<int> AttributeName = new List<int>(), AttributeValue = new List<int>();
            public Dictionary<int, string> Text;
            private readonly Dictionary<(string, string, string), int> _names = new Dictionary<(string, string, string), int>();
            private readonly Dictionary<string, int> _values = new Dictionary<string, int>(StringComparer.Ordinal);

            public XmlTree Read(XmlReader reader)
            {
                // The open elements and the last child each has so far
                var open = new List<int>();
                var lastChild = new List<int>();
                while (reader.Read())
                {
                    switch (reader.NodeType)
                    {
                        case XmlNodeType.Element:
                            var e = Name.Count;
                            var parent = open.Count > 0 ? open[open.Count - 1] : -1;
                            Name.Add(NameId(reader));
                            Parent.Add(parent);
                            FirstChild.Add(-1);
                            NextSibling.Add(-1);
                            AttributeStart.Add(AttributeName.Count);
                            if (parent >= 0)
                            {
                                var last = lastChild[lastChild.Count - 1];
                                if (last < 0) FirstChild[parent] = e;
                                else NextSibling[last] = e;
                                lastChild[lastChild.Count - 1] = e;
                            }
                            if (reader.MoveToFirstAttribute())
                            {
                                do
                                {
                                    AttributeName.Add(NameId(reader));
                                    AttributeValue.Add(ValueId(reader.Value));
                                } while (reader.MoveToNextAttribute());
                                reader.MoveToElement();
                            }
                            if (!reader.IsEmptyElement) { open.Add(e); lastChild.Add(-1); }
                            break;
                        case XmlNodeType.EndElement:
                            // <a></a> keeps its two tags when copied (empty text, like XElement's), <a/> stays one
                            var closed = open[open.Count - 1];
                            if (FirstChild[closed] < 0 && (Text == null || !Text.ContainsKey(closed))) (Text ?? (Text = new Dictionary<int, string>()))[closed] = "";
                            open.RemoveAt(open.Count - 1);
                            lastChild.RemoveAt(lastChild.Count - 1);
                            break;
                        case XmlNodeType.Text:
                        case XmlNodeType.CDATA:
                        case XmlNodeType.SignificantWhitespace:
                            if (open.Count == 0) break;
                            var owner = open[open.Count - 1];
                            if (Text == null) Text = new Dictionary<int, string>();
                            Text[owner] = Text.TryGetValue(owner, out var before) ? before + reader.Value : reader.Value;
                            break;
                    }
                }
                if (Name.Count == 0) throw new XmlException("Root element is missing.");
                return new XmlTree(this);
            }

            private int NameId(XmlReader reader)
            {
                var key = (reader.Prefix, reader.LocalName, reader.NamespaceURI);
                if (_names.TryGetValue(key, out var id)) return id;
                id = LocalNames.Count;
                Prefixes.Add(reader.Prefix);
                LocalNames.Add(reader.LocalName);
                Namespaces.Add(reader.NamespaceURI);
                return _names[key] = id;
            }

            private int ValueId(string value)
            {
                if (_values.TryGetValue(value, out var id)) return id;
                id = Values.Count;
                Values.Add(value);
                return _values[value] = id;
            }
        }

        #endregion
    }
}
