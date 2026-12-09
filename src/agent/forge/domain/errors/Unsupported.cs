// A provider cannot do what was asked: it cannot enforce a role's policy, or it has no model for a tier.
class Unsupported(string message) : Exception(message);
