using System.Collections;
using System.Globalization;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Bonyan.Layer.Application.Services;

namespace Bonyan.Http.Client;

public class BonApplicationServiceClientProxy<TService> : DispatchProxy
    where TService : class, IBonApplicationService
{
    private HttpClient _httpClient = default!;
    private BonRemoteServiceClientOptions _options = default!;
    private readonly object _descriptionLock = new();
    private Lazy<Task<IReadOnlyList<BonRemoteServiceDescription>>>? _description;

    public static TService Create(
        HttpClient httpClient,
        BonRemoteServiceClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);

        var service = DispatchProxy.Create<TService, BonApplicationServiceClientProxy<TService>>();
        var proxy = (BonApplicationServiceClientProxy<TService>)(object)service;
        proxy._httpClient = httpClient;
        proxy._options = options;
        proxy._description = proxy.CreateDescriptionLoader();
        return service;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        args ??= Array.Empty<object?>();

        if (targetMethod.DeclaringType == typeof(object))
        {
            return targetMethod.Name switch
            {
                nameof(ToString) => $"Bonyan HTTP client proxy for {typeof(TService).FullName}",
                nameof(GetHashCode) => RuntimeHelpers.GetHashCode(this),
                nameof(Equals) => ReferenceEquals(this, args.FirstOrDefault()),
                _ => targetMethod.Invoke(this, args)
            };
        }

        if (targetMethod.IsSpecialName)
        {
            throw new NotSupportedException(
                $"Remote application-service property '{targetMethod.Name}' cannot be used by a client proxy.");
        }

        var returnType = targetMethod.ReturnType;
        if (returnType == typeof(Task))
        {
            return InvokeWithoutResultAsync(targetMethod, args);
        }

        if (returnType.IsGenericType &&
            returnType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            return InvokeGenericTask(targetMethod, args, returnType.GetGenericArguments()[0]);
        }

        if (returnType == typeof(ValueTask))
        {
            return new ValueTask(InvokeWithoutResultAsync(targetMethod, args));
        }

        if (returnType.IsGenericType &&
            returnType.GetGenericTypeDefinition() == typeof(ValueTask<>))
        {
            return InvokeGenericValueTask(targetMethod, args, returnType.GetGenericArguments()[0]);
        }

        throw new NotSupportedException(
            $"Remote application-service method '{targetMethod.Name}' must return Task, Task<T>, ValueTask, or ValueTask<T>.");
    }

    private object InvokeGenericTask(
        MethodInfo targetMethod,
        object?[] args,
        Type resultType)
    {
        return typeof(BonApplicationServiceClientProxy<TService>)
            .GetMethod(
                nameof(InvokeWithResultAsync),
                BindingFlags.Instance | BindingFlags.NonPublic)!
            .MakeGenericMethod(resultType)
            .Invoke(this, new object[] { targetMethod, args })!;
    }

    private object InvokeGenericValueTask(
        MethodInfo targetMethod,
        object?[] args,
        Type resultType)
    {
        var task = InvokeGenericTask(targetMethod, args, resultType);
        return Activator.CreateInstance(typeof(ValueTask<>).MakeGenericType(resultType), task)!;
    }

    private async Task InvokeWithoutResultAsync(
        MethodInfo targetMethod,
        object?[] args)
    {
        using var response = await SendAsync(targetMethod, args);
        await EnsureSuccessAsync(response, targetMethod);
    }

    private async Task<TResult> InvokeWithResultAsync<TResult>(
        MethodInfo targetMethod,
        object?[] args)
    {
        using var response = await SendAsync(targetMethod, args);
        await EnsureSuccessAsync(response, targetMethod);

        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
        {
            return default!;
        }

        var result = await response.Content.ReadFromJsonAsync<TResult>(
            _options.JsonSerializerOptions,
            GetCancellationToken(targetMethod, args));

        return result!;
    }

    private async Task<HttpResponseMessage> SendAsync(
        MethodInfo targetMethod,
        object?[] args)
    {
        var cancellationToken = GetCancellationToken(targetMethod, args);
        var service = await GetRemoteServiceAsync(cancellationToken);
        var action = service.Actions.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, targetMethod.Name, StringComparison.Ordinal) ||
            string.Equals(candidate.ClientName, RemoveAsync(targetMethod.Name), StringComparison.OrdinalIgnoreCase));

        if (action == null)
        {
            throw new InvalidOperationException(
                $"Remote action '{targetMethod.Name}' was not found for contract '{typeof(TService).FullName}'.");
        }

        var route = action.Route;
        object? body = null;
        var query = new List<KeyValuePair<string, string>>();
        var pathParameterIndex = 0;

        for (var index = 0; index < action.Parameters.Count; index++)
        {
            var parameter = action.Parameters[index];
            var value = index < args.Length ? args[index] : null;
            var source = parameter.Source;

            if (value == null && !parameter.IsOptional &&
                !string.Equals(source, "Special", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentNullException(
                    parameter.Name,
                    $"Required remote argument '{parameter.Name}' was not provided.");
            }

            if (string.Equals(source, "Path", StringComparison.OrdinalIgnoreCase))
            {
                var token = pathParameterIndex++ == 0 ? "id" : parameter.Name;
                route = ReplaceRouteToken(route, token, value);
            }
            else if (string.Equals(source, "Body", StringComparison.OrdinalIgnoreCase))
            {
                body = value;
            }
            else if (!string.Equals(source, "Special", StringComparison.OrdinalIgnoreCase))
            {
                AddQueryValues(query, parameter.Name, value);
            }
        }

        var requestUri = BuildRequestUri(route, query);
        using var request = new HttpRequestMessage(
            new HttpMethod(action.HttpMethod),
            requestUri);

        if (body != null)
        {
            request.Content = JsonContent.Create(
                body,
                body.GetType(),
                mediaType: null,
                options: _options.JsonSerializerOptions);
        }

        return await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
    }

    private async Task<BonRemoteServiceDescription> GetRemoteServiceAsync(
        CancellationToken cancellationToken)
    {
        if (_httpClient.BaseAddress == null)
        {
            throw new InvalidOperationException(
                $"The HttpClient for '{typeof(TService).FullName}' must have a BaseAddress.");
        }

        var descriptionLoader = GetDescriptionLoader();
        IReadOnlyList<BonRemoteServiceDescription> description;
        try
        {
            description = await descriptionLoader.Value.WaitAsync(cancellationToken);
        }
        catch
        {
            ResetFaultedDescriptionLoader(descriptionLoader);
            throw;
        }

        var contractName = typeof(TService).FullName;

        var service = description.FirstOrDefault(candidate =>
            !string.IsNullOrWhiteSpace(_options.RemoteServiceName)
                ? string.Equals(
                    candidate.Name,
                    _options.RemoteServiceName,
                    StringComparison.OrdinalIgnoreCase)
                : candidate.Contracts.Any(contract =>
                    string.Equals(contract, contractName, StringComparison.Ordinal)));

        return service ?? throw new InvalidOperationException(
            $"No remote Bonyan service was registered for contract '{contractName}'.");
    }

    private Lazy<Task<IReadOnlyList<BonRemoteServiceDescription>>> GetDescriptionLoader()
    {
        lock (_descriptionLock)
        {
            return _description ??= CreateDescriptionLoader();
        }
    }

    private void ResetFaultedDescriptionLoader(
        Lazy<Task<IReadOnlyList<BonRemoteServiceDescription>>> descriptionLoader)
    {
        if (!descriptionLoader.IsValueCreated || !descriptionLoader.Value.IsFaulted)
        {
            return;
        }

        lock (_descriptionLock)
        {
            if (ReferenceEquals(_description, descriptionLoader))
            {
                _description = CreateDescriptionLoader();
            }
        }
    }

    private Lazy<Task<IReadOnlyList<BonRemoteServiceDescription>>> CreateDescriptionLoader() =>
        new(
            LoadDescriptionAsync,
            LazyThreadSafetyMode.ExecutionAndPublication);

    private async Task<IReadOnlyList<BonRemoteServiceDescription>> LoadDescriptionAsync()
    {
        var description = await _httpClient.GetFromJsonAsync<
            IReadOnlyList<BonRemoteServiceDescription>>(
            _options.ApiDescriptionPath,
            _options.JsonSerializerOptions);

        return description ?? Array.Empty<BonRemoteServiceDescription>();
    }

    private static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        MethodInfo targetMethod)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var responseBody = response.Content == null
            ? null
            : await response.Content.ReadAsStringAsync();
        var remoteError = BonRemoteServiceError.TryParse(
            responseBody,
            (int)response.StatusCode);

        throw new BonRemoteServiceException(
            response.StatusCode,
            responseBody,
            remoteError?.Message ??
            $"Remote call '{typeof(TService).Name}.{targetMethod.Name}' failed with HTTP {(int)response.StatusCode}.",
            remoteError);
    }

    private static CancellationToken GetCancellationToken(
        MethodInfo targetMethod,
        object?[] args)
    {
        var parameters = targetMethod.GetParameters();
        for (var index = 0; index < parameters.Length && index < args.Length; index++)
        {
            if (parameters[index].ParameterType == typeof(CancellationToken) &&
                args[index] is CancellationToken cancellationToken)
            {
                return cancellationToken;
            }
        }

        return CancellationToken.None;
    }

    private static string BuildRequestUri(
        string route,
        IReadOnlyCollection<KeyValuePair<string, string>> query)
    {
        var builder = new StringBuilder(route.TrimStart('/'));
        if (query.Count == 0)
        {
            return builder.ToString();
        }

        builder.Append('?');
        builder.Append(string.Join(
            "&",
            query.Select(item =>
                $"{Uri.EscapeDataString(item.Key)}={Uri.EscapeDataString(item.Value)}")));
        return builder.ToString();
    }

    private static string ReplaceRouteToken(
        string route,
        string token,
        object? value)
    {
        var text = ConvertToString(value);
        return route
            .Replace(
                $"{{{token}}}",
                Uri.EscapeDataString(text),
                StringComparison.OrdinalIgnoreCase)
            .Replace(
                $"{{{token}?}}",
                Uri.EscapeDataString(text),
                StringComparison.OrdinalIgnoreCase);
    }

    private static void AddQueryValues(
        ICollection<KeyValuePair<string, string>> query,
        string name,
        object? value)
    {
        if (value == null)
        {
            return;
        }

        if (value is string || value.GetType().IsPrimitive || value is Guid ||
            value is DateTime || value is DateTimeOffset || value is decimal ||
            value is DateOnly || value is TimeOnly || value is TimeSpan ||
            value.GetType().IsEnum)
        {
            query.Add(new KeyValuePair<string, string>(name, ConvertToString(value)));
            return;
        }

        if (value is IEnumerable enumerable)
        {
            foreach (var item in enumerable)
            {
                if (item != null)
                {
                    query.Add(new KeyValuePair<string, string>(name, ConvertToString(item)));
                }
            }

            return;
        }

        foreach (var property in value.GetType()
                     .GetProperties(BindingFlags.Instance | BindingFlags.Public)
                     .Where(property => property.CanRead))
        {
            var propertyValue = property.GetValue(value);
            AddQueryValues(query, property.Name, propertyValue);
        }
    }

    private static string ConvertToString(object? value)
    {
        return value switch
        {
            null => string.Empty,
            DateTime dateTime => dateTime.ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("O", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }

    private static string RemoveAsync(string value)
    {
        var name = value.EndsWith("Async", StringComparison.Ordinal)
            ? value[..^"Async".Length]
            : value;
        return name.Length == 0
            ? name
            : char.ToLowerInvariant(name[0]) + name[1..];
    }
}
