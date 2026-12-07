using System.Security.Cryptography;
using System.Text;
using Grpc.Core;
using Grpc.Core.Interceptors;

namespace RiskService.Assessment;

internal sealed class AgentAccessInterceptor(IConfiguration configuration) : Interceptor
{
    private const string BearerPrefix = "Bearer ";
    private readonly byte[]? tokenHash = HashToken(configuration["RiskAccess:AgentToken"]);

    public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request,
        ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation)
    {
        var httpRequest = context.GetHttpContext().Request;
        var authorization = httpRequest.Headers.Authorization;
        if (!httpRequest.IsHttps ||
            tokenHash is null ||
            authorization.Count != 1 ||
            authorization[0] is not { } header ||
            !header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase) ||
            !CryptographicOperations.FixedTimeEquals(tokenHash, Hash(header[BearerPrefix.Length..])))
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "A service credential over TLS is required."));
        }

        return continuation(request, context);
    }

    private static byte[]? HashToken(string? token) =>
        string.IsNullOrWhiteSpace(token) ? null : Hash(token);

    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
