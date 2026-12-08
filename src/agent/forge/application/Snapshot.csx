using System.Collections.Generic;

// An issue or a change proposal as the request files store it: its document, and its comments.
sealed record Snapshot(JObject Document, IReadOnlyList<Comment> Comments);
