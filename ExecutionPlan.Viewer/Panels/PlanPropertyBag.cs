using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using ExecutionPlan.Core;

namespace ExecutionPlan.Viewer
{
    // Rows of the Properties panel (PlanProperties) as the object a PropertyGridControl shows: every row a read-only property, one with rows under it expandable with its own text as the value
    // The grid asks the descriptors for everything (no reflection over a type), so rows can have any name: "[1]", "Actual Number of Rows Read"
    internal sealed class PlanPropertyBag : ICustomTypeDescriptor
    {
        #region The rows

        private readonly string _text;
        private readonly PropertyDescriptorCollection _properties;

        public PlanPropertyBag(IReadOnlyList<PlanProperty> rows, string text = "")
        {
            _text = text ?? "";
            // The grid keys its rows by name (a dotted path for the rows under a row): positions, not the shown names
            _properties = new PropertyDescriptorCollection(rows.Select((r, i) => (PropertyDescriptor)new Row(r, "p" + i.ToString(CultureInfo.InvariantCulture))).ToArray(), true);
        }

        public override string ToString() => _text;

        // The row of the grid a descriptor stands for (its mark, its share); null for another descriptor
        public static PlanProperty Of(PropertyDescriptor descriptor) => (descriptor as Row)?.Property;

        #endregion

        #region ICustomTypeDescriptor

        // The rows; the rest as for any object
        public PropertyDescriptorCollection GetProperties() => _properties;
        public PropertyDescriptorCollection GetProperties(Attribute[] attributes) => _properties;
        public object GetPropertyOwner(PropertyDescriptor pd) => this;
        public TypeConverter GetConverter() => Expandable.Instance;
        public AttributeCollection GetAttributes() => AttributeCollection.Empty;
        public string GetClassName() => null;
        public string GetComponentName() => null;
        public EventDescriptor GetDefaultEvent() => null;
        public PropertyDescriptor GetDefaultProperty() => null;
        public object GetEditor(Type editorBaseType) => null;
        public EventDescriptorCollection GetEvents() => EventDescriptorCollection.Empty;
        public EventDescriptorCollection GetEvents(Attribute[] attributes) => EventDescriptorCollection.Empty;

        #endregion

        #region Rows and nested bags for the grid

        // A row: its name shown, its value as is; the rows under it make its value another bag
        private sealed class Row : PropertyDescriptor
        {
            private readonly PlanProperty _row;
            // Made with the row, never on demand: the grid reads values while it measures its rows, and a new object
            // there made it rebuild the rows it was going through ("Collection was modified" in its paint)
            private readonly PlanPropertyBag _children;
            // A truth value (Figures.Flag): a bool, which the grid shows as a check box
            private readonly bool? _flag;

            public Row(PlanProperty row, string key)
                : base(key, new Attribute[] { new CategoryAttribute(row.Category ?? "Misc") })
            {
                _row = row;
                if (row.Children.Count > 0) _children = new PlanPropertyBag(row.Children, row.Value);
                else _flag = Figures.Flag(row.Value);
            }

            private bool HasChildren => _row.Children.Count > 0;
            public PlanProperty Property => _row;

            public override string DisplayName => _row.Name;
            public override Type ComponentType => typeof(PlanPropertyBag);
            // Not read-only: the grid greys read-only rows; their editor is read-only, and SetValue keeps the value
            public override bool IsReadOnly => false;
            public override Type PropertyType => HasChildren ? typeof(PlanPropertyBag) : _flag.HasValue ? typeof(bool) : typeof(string);
            public override TypeConverter Converter => HasChildren ? Expandable.Instance : base.Converter;
            public override object GetValue(object component) => HasChildren ? _children : _flag.HasValue ? _flag.Value : (object)_row.Value;
            public override bool CanResetValue(object component) => false;
            public override void ResetValue(object component) { }
            public override void SetValue(object component, object value) { }
            public override bool ShouldSerializeValue(object component) => false;
        }

        // A bag shows as its text and opens into its rows
        private sealed class Expandable : ExpandableObjectConverter
        {
            public static readonly Expandable Instance = new Expandable();

            public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType) =>
                destinationType == typeof(string) ? value?.ToString() ?? "" : base.ConvertTo(context, culture, value, destinationType);

            public override PropertyDescriptorCollection GetProperties(ITypeDescriptorContext context, object value, Attribute[] attributes) =>
                (value as PlanPropertyBag)?.GetProperties() ?? PropertyDescriptorCollection.Empty;

            public override bool GetPropertiesSupported(ITypeDescriptorContext context) => true;
        }

        #endregion
    }
}
