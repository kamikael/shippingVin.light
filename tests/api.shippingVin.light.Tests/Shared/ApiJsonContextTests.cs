using System.Reflection;
using Refit;
using shared.shippingVin.light.Api;

namespace api.shippingVin.light.Tests.Shared;

/// <summary>Chaque DTO envoyé ou reçu par une interface Refit doit être déclaré dans ApiJsonContext.</summary>
public sealed class ApiJsonContextTests
{
    public static TheoryData<string, Type> RefitTypes()
    {
        var data = new TheoryData<string, Type>();
        var interfaces = typeof(IAuthApi).Assembly.GetTypes()
            .Where(t => t.IsInterface && t.Namespace == typeof(IAuthApi).Namespace && t.Name.EndsWith("Api"));

        foreach (var api in interfaces)
        {
            foreach (var method in api.GetMethods())
            {
                if (method.ReturnType.IsGenericType && method.ReturnType.GetGenericTypeDefinition() == typeof(Task<>))
                {
                    Add(data, $"{api.Name}.{method.Name} (réponse)", method.ReturnType.GetGenericArguments()[0]);
                }

                foreach (var parameter in method.GetParameters().Where(p => p.GetCustomAttribute<BodyAttribute>() is not null))
                {
                    Add(data, $"{api.Name}.{method.Name} ({parameter.Name})", parameter.ParameterType);
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(RefitTypes))]
    public void Dto_is_registered(string usage, Type type) =>
        Assert.True(ApiJsonContext.Default.GetTypeInfo(type) is not null, $"{usage} : ajoutez [JsonSerializable(typeof({type.Name}))] à ApiJsonContext.");

    private static void Add(TheoryData<string, Type> data, string usage, Type type)
    {
        if (type != typeof(Stream) && type != typeof(string))
        {
            data.Add(usage, type);
        }
    }
}
