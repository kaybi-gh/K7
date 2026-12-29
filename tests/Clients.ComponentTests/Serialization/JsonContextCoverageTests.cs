using System.Reflection;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Serialization;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Interfaces;
using K7.Shared.Json;
using K7.Shared.Services;

namespace K7.Clients.ComponentTests.Serialization;

/// <summary>
/// The NativeAOT client has no reflection-based JSON: every type it reads or writes must be in a
/// source-generated context. These tests catch a type added to an API or a form without one.
/// </summary>
[TestFixture]
public class JsonContextCoverageTests
{
    private static readonly HashSet<Type> NotJson =
    [
        typeof(void), typeof(string), typeof(bool), typeof(byte[]), typeof(Stream), typeof(HttpResponseMessage)
    ];

    [Test]
    public void K7JsonContext_ShouldDescribeEveryServerResult_WhenTheServiceReturnsData()
    {
        var missing = ServerServiceMethods()
            .Select(method => ResultType(method.ReturnType))
            .OfType<Type>()
            .Where(type => !NotJson.Contains(type) && !type.IsPrimitive && !type.IsEnum && type != typeof(Guid))
            .Distinct()
            .Where(type => !K7JsonContext.Default.Options.TryGetTypeInfo(type, out _))
            .Select(type => type.FullName)
            .ToList();

        string.Join(", ", missing).Should().BeEmpty();
    }

    [Test]
    public void K7JsonContext_ShouldDescribeEveryServerArgument_WhenTheServiceSendsABody()
    {
        var missing = ServerServiceMethods()
            .SelectMany(method => method.GetParameters())
            .Select(parameter => Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType)
            .Where(type => type.Namespace?.StartsWith("K7.", StringComparison.Ordinal) == true && !type.IsEnum)
            .Distinct()
            .Where(type => !K7JsonContext.Default.Options.TryGetTypeInfo(type, out _))
            .Select(type => type.FullName)
            .ToList();

        string.Join(", ", missing).Should().BeEmpty();
    }

    [Test]
    public void K7JsonContext_ShouldDescribeEveryBody_WhenTheServiceBuildsItItself()
    {
        var types = SentAndReadTypes().Distinct().ToList();

        types.Should().Contain(typeof(FixDiagnosticItemsRequest), "the calls of the service are read");
        string.Join(", ", types
            .Where(type => !K7JsonContext.Default.Options.TryGetTypeInfo(type, out _))
            .Select(type => type.FullName)).Should().BeEmpty();
    }

    [Test]
    public void SettingsFormJsonContext_ShouldDescribeEveryTrackedForm_WhenAPageTracksIt()
    {
        var tracked = typeof(SettingsFormTracker<>).Assembly.GetTypes()
            .Where(type => type.Namespace?.StartsWith("K7.Clients.Shared.UI", StringComparison.Ordinal) == true)
            .SelectMany(type => type.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .Select(field => field.FieldType)
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(SettingsFormTracker<>))
            .Select(type => type.GetGenericArguments()[0])
            .Where(type => !type.IsGenericParameter)
            .Distinct()
            .ToList();

        tracked.Should().NotBeEmpty();
        tracked.Where(type => SettingsFormJsonContext.Default.GetTypeInfo(type) is null)
            .Select(type => type.FullName)
            .Should().BeEmpty();
    }

    // Every public method of the HTTP services of K7.Shared (K7ServerService, PublicShareService...),
    // the interfaces they implement included.
    private static IEnumerable<MethodInfo> ServerServiceMethods() =>
        typeof(K7ServerService).Assembly.GetTypes()
            .Where(type => type.IsClass && type.Namespace == typeof(K7ServerService).Namespace)
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Concat(typeof(IK7ServerService).GetMethods());

    // The type argument of each call to the K7Json methods. A body the service builds itself is in none of
    // its signatures: only the compiled code names it.
    private static IEnumerable<Type> SentAndReadTypes()
    {
        const byte call = 0x28;
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
            | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        foreach (var method in typeof(K7ServerService).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(K7ServerService).Namespace && !type.ContainsGenericParameters)
            .SelectMany(type => type.GetMethods(all)))
        {
            var code = method.GetMethodBody()?.GetILAsByteArray() ?? [];
            for (var i = 0; i + 4 < code.Length; i++)
            {
                // 0x2B: a method with its type arguments.
                if (code[i] != call || code[i + 4] != 0x2B)
                    continue;

                MethodBase? called;
                try
                {
                    called = method.Module.ResolveMethod(BitConverter.ToInt32(code, i + 1));
                }
                catch (ArgumentException)
                {
                    continue;
                }

                if (called?.DeclaringType == typeof(K7JsonHttpExtensions)
                    && called.GetGenericArguments() is [{ IsGenericParameter: false } type])
                    yield return type;
            }
        }
    }

    private static Type? ResultType(Type returnType)
    {
        if (!returnType.IsGenericType)
            return null;

        var definition = returnType.GetGenericTypeDefinition();
        if (definition != typeof(Task<>) && definition != typeof(ValueTask<>))
            return null;

        var result = returnType.GetGenericArguments()[0];
        return Nullable.GetUnderlyingType(result) ?? result;
    }
}
