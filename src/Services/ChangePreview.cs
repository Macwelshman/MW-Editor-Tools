using System;

namespace MW.EditorTools.Services
{
    [Serializable]
    public sealed class ChangePreview
    {
        public string id, source, destination;
        public PreviewRow[] changes;
        public string[] validation;

        internal ChangePreview(string source, string destination, PreviewRow[] changes, params string[] validation)
        {
            id = Guid.NewGuid().ToString("N");
            this.source = source;
            this.destination = destination;
            this.changes = changes;
            this.validation = validation;
        }

        internal static void Require(ChangePreview preview, string id)
        {
            if (preview == null || !string.Equals(preview.id, id, StringComparison.Ordinal))
                throw new InvalidOperationException("This preview has expired. Create a new preview.");
        }
    }

    [Serializable]
    public sealed class PreviewRow
    {
        public string label, before, after;
        public bool selectable;

        internal PreviewRow(string label, string before, string after, bool selectable = false)
        {
            this.label = label;
            this.before = before;
            this.after = after;
            this.selectable = selectable;
        }
    }
}
