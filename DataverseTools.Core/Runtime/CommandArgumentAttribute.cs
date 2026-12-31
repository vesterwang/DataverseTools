namespace DataverseTools.Core.Runtime;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class CommandArgumentAttribute(string name) : Attribute
{
    public string Name { get; } = name;
    public string[] Aliases { get; set; } = [];
    public string[] AllowedValues { get; set; } = [];
    public bool Required { get; set; }
    public bool RequiresExplicitValue { get; set; }
    public Type ValueType { get; set; } = typeof(string);
    public double Min { get; set; } = double.NaN;
    public double Max { get; set; } = double.NaN;
}