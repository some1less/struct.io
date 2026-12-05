namespace Struct.BLL.Core.Recommendation;

/// <summary>The pinned parts of a request cannot start a build; the API answers 400 with the message.</summary>
public class InvalidPinnedPartsException(string message) : Exception(message);
