using DataverseTools.Core.Commands.Core;
using System.Reflection;

namespace DataverseTools.Tests.Templates;

internal static class TemplateTestReflectionHelper
{
    public static string RenderTemplate(string templateFileName)
    {
        var rendererType = GetRendererType();
        var method = rendererType.GetMethod("Render", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(method);
        return (string)method!.Invoke(null, [templateFileName])!;
    }

    public static string InvokeBuildHtml(Type outerType, string nestedTypeName, params object?[] arguments)
    {
        var nested = outerType.GetNestedType(nestedTypeName, BindingFlags.NonPublic);
        Assert.NotNull(nested);

        var method = nested!.GetMethod("BuildHtml", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        return (string)method!.Invoke(null, arguments)!;
    }

    public static void WriteSharedAssets(string outputDirectory)
    {
        var rendererType = GetRendererType();
        var method = rendererType.GetMethod("WriteSharedAssets", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(method);
        method!.Invoke(null, [outputDirectory]);
    }

    public static void WriteAssets(string outputDirectory, params string[] fileNames)
    {
        var rendererType = GetRendererType();
        var method = rendererType.GetMethod("WriteAssets", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(method);
        method!.Invoke(null, [outputDirectory, fileNames]);
    }

    public static string GetSharedScripts()
    {
        var rendererType = GetRendererType();
        var method = rendererType.GetMethod("GetSharedScripts", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(method);
        return (string)method!.Invoke(null, [])!;
    }

    public static Type GetCoreType(string fullName)
    {
        var type = typeof(OpenFastSearchCommand).Assembly.GetType(fullName);
        Assert.NotNull(type);
        return type!;
    }

    private static Type GetRendererType()
    {
        return GetCoreType("DataverseTools.Core.Commands.Templates.HtmlTemplateRenderer");
    }
}
