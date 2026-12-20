using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NexusTerm.Application.Interfaces;
using NexusTerm.Application.UseCases;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public sealed class GetCredentialForProtocolUseCaseTests
{
    private sealed class FakeCredentialRepository : ICredentialRepository
    {
        private readonly List<Credential> _credentials;
        public FakeCredentialRepository(params Credential[] credentials) => _credentials = credentials.ToList();
        public Task<Credential> GetByIdAsync(Guid id) => throw new NotImplementedException();
        public Task<IReadOnlyList<Credential>> GetByProtocolAsync(ProtocolType protocol)
            => Task.FromResult<IReadOnlyList<Credential>>(_credentials.Where(c => c.SupportsProtocol(protocol)).ToList());
        public Task<IReadOnlyList<Credential>> GetAllAsync() => Task.FromResult<IReadOnlyList<Credential>>(_credentials);
        public Task<Guid> SaveAsync(Credential credential) => Task.FromResult(credential.Id);
        public Task DeleteAsync(Guid id) => Task.CompletedTask;
        public Task<bool> ExistsAsync(string name) => Task.FromResult(false);
    }

    private static Credential CreateCredential(string iconKey, string? privateKeyPath)
        => new(
            name: "Custom Server",
            username: "admin",
            encryptedPassword: new byte[64],
            supportedProtocols: ProtocolType.SSH,
            iconKey: iconKey,
            privateKeyPath: privateKeyPath);

    [Fact]
    public async Task ExecuteAsync_WithCustomIconKey_PreservesIconKeyInDto()
    {
        var customIcon = "user:my_custom_icon";
        var repository = new FakeCredentialRepository(CreateCredential(customIcon, null));
        var useCase = new GetCredentialForProtocolUseCase(repository);

        var results = await useCase.ExecuteAsync(ProtocolType.SSH);

        var dto = Assert.Single(results);
        Assert.Equal(customIcon, dto.IconKey);
    }

    [Fact]
    public async Task ExecuteAsync_WithPrivateKeyPath_PreservesPrivateKeyPathInDto()
    {
        var keyPath = @"C:\keys\id_ed25519";
        var repository = new FakeCredentialRepository(CreateCredential("internal:connection", keyPath));
        var useCase = new GetCredentialForProtocolUseCase(repository);

        var results = await useCase.ExecuteAsync(ProtocolType.SSH);

        var dto = Assert.Single(results);
        Assert.Equal(keyPath, dto.PrivateKeyPath);
    }

    [Fact]
    public async Task ExecuteAsync_WithInternalIcon_FallsBackToDefaultIconKey()
    {
        var repository = new FakeCredentialRepository(CreateCredential("internal:connection", null));
        var useCase = new GetCredentialForProtocolUseCase(repository);

        var results = await useCase.ExecuteAsync(ProtocolType.SSH);

        var dto = Assert.Single(results);
        Assert.Equal("internal:connection", dto.IconKey);
    }

    [Fact]
    public async Task ExecuteAsync_WithMixedProtocols_ReturnsOnlyMatchingCredentials()
    {
        var sshCred = CreateCredential("user:icon_a", null);
        var rdpOnly = new Credential("RDP Only", "rdpuser", new byte[64], ProtocolType.RDP);
        var repository = new FakeCredentialRepository(sshCred, rdpOnly);
        var useCase = new GetCredentialForProtocolUseCase(repository);

        var results = await useCase.ExecuteAsync(ProtocolType.SSH);

        var dto = Assert.Single(results);
        Assert.Equal(sshCred.Id, dto.Id);
        Assert.Equal("user:icon_a", dto.IconKey);
    }
}
