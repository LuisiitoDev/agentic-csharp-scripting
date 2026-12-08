using System.Collections.Generic;

// A comment on an issue or a change proposal.
sealed record Comment(string AuthorLogin, string Body, string CreatedAt, JObject Raw);
