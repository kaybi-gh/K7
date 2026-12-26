namespace K7.Demo;

/// <summary>A failure explained by its message alone: printed without a stack trace.</summary>
internal sealed class DemoException(string message) : Exception(message);
