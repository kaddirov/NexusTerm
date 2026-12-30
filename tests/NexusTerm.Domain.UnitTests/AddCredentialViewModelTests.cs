using System;
using System.Collections.Generic;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using NexusTerm.Application.Interfaces;
using NexusTerm.Application.UseCases;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Models;
using NexusTerm.Presentation.ViewModels;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public class AddCredentialViewModelTests
{
    private sealed class ReversibleFakeVault : IDpapiVault
    {
        private const int MinLength = 32;

        public Task<byte[]> EncryptAsync(SecureString secret)
        {
            IntPtr bstr = System.Runtime.InteropServices.Marshal.SecureStringToBSTR(secret);
            try
            {
                string plain = System.Runtime.InteropServices.Marshal.PtrToStringBSTR(bstr) ?? string.Empty;
                byte[] payload = Encoding.Unicode.GetBytes(plain);
                byte[] result = new byte[Math.Max(MinLength, 8 + payload.Length)];
                result[0] = (byte)'N'; result[1] = (byte)'T'; result[2] = (byte)'X'; result[3] = (byte)'1';
                BitConverter.GetBytes(payload.Length).CopyTo(result, 4);
                payload.CopyTo(result, 8);
                return Task.FromResult(result);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.ZeroFreeBSTR(bstr);
            }
        }

        public Task<SecureString> DecryptAsync(byte[] encryptedData)
        {
            if (encryptedData.Length < 8 || encryptedData[0] != (byte)'N')
            {
                throw new System.Security.Cryptography.CryptographicException("Invalid fake vault payload.");
            }

            int length = BitConverter.ToInt32(encryptedData, 4);
            string plain = Encoding.Unicode.GetString(encryptedData, 8, length);

            var secure = new SecureString();
            foreach (char c in plain)
            {
                secure.AppendChar(c);
            }

            secure.MakeReadOnly();
            return Task.FromResult(secure);
        }
    }

    private sealed class FakeCredentialRepository : ICredentialRepository
    {
        public Credential? LastSaved { get; private set; }

        public Task<Guid> SaveAsync(Credential credential)
        {
            LastSaved = credential;
            return Task.FromResult(credential.Id);
        }

        public Task<Credential> GetByIdAsync(Guid id) => throw new NotImplementedException();
        public Task<IReadOnlyList<Credential>> GetAllAsync() => Task.FromResult<IReadOnlyList<Credential>>(Array.Empty<Credential>());
        public Task<IReadOnlyList<Credential>> GetByProtocolAsync(ProtocolType protocol) => Task.FromResult<IReadOnlyList<Credential>>(Array.Empty<Credential>());
        public Task DeleteAsync(Guid id) => Task.CompletedTask;
        public Task<bool> ExistsAsync(string name) => Task.FromResult(false);
    }

    private sealed class FakeAuditLogger : ISecureAuditLogger
    {
        public Task LogCredentialAccessAsync(Guid credentialId, string credentialName, string action) => Task.CompletedTask;
        public Task LogConnectionAttemptAsync(Guid credentialId, string protocol, string hostname, bool success) => Task.CompletedTask;
        public Task LogDecryptionAsync(Guid credentialId) => Task.CompletedTask;
    }

    private static (SaveCredentialUseCase saveUseCase, GetCredentialPlaintextPasswordUseCase getPasswordUseCase) CreateUseCases(FakeCredentialRepository repo)
    {
        var audit = new FakeAuditLogger();
        var vault = new ReversibleFakeVault();
        var saveUseCase = new SaveCredentialUseCase(repo, vault, audit);
        var getPasswordUseCase = new GetCredentialPlaintextPasswordUseCase(repo, vault, audit);
        return (saveUseCase, getPasswordUseCase);
    }

    [Fact]
    public void CanSave_Initially_ReturnsFalse_WhenRequiredFieldsAreEmpty()
    {
        // Arrange
        var repo = new FakeCredentialRepository();
        var (saveUseCase, getPasswordUseCase) = CreateUseCases(repo);
        var vm = new AddCredentialViewModel(saveUseCase, getPasswordUseCase);

        // Act & Assert
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public void CanSave_ReturnsTrue_WhenAllRequiredFieldsProvided()
    {
        // Arrange
        var repo = new FakeCredentialRepository();
        var (saveUseCase, getPasswordUseCase) = CreateUseCases(repo);
        var vm = new AddCredentialViewModel(saveUseCase, getPasswordUseCase)
        {
            Name = "Production Server",
            Username = "admin",
            SupportsSsh = true
        };

        var sec = new SecureString();
        sec.AppendChar('p');
        sec.AppendChar('a');
        sec.AppendChar('s');
        sec.AppendChar('s');
        sec.MakeReadOnly();
        vm.Password = sec;

        // Act & Assert
        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task SaveCommand_ExecutesSuccessfully_AndRaisesCloseRequested()
    {
        // Arrange
        var repo = new FakeCredentialRepository();
        var (saveUseCase, getPasswordUseCase) = CreateUseCases(repo);
        var vm = new AddCredentialViewModel(saveUseCase, getPasswordUseCase)
        {
            Name = "Deploy Bot",
            Username = "deploy",
            SupportsSsh = true
        };

        var sec = new SecureString();
        sec.AppendChar('s');
        sec.AppendChar('e');
        sec.AppendChar('c');
        sec.AppendChar('r');
        sec.AppendChar('e');
        sec.AppendChar('t');
        sec.MakeReadOnly();
        vm.Password = sec;

        bool closeRequested = false;
        bool closeSuccess = false;
        vm.CloseRequested += success =>
        {
            closeRequested = true;
            closeSuccess = success;
        };

        // Act
        vm.SaveCommand.Execute(null);

        // Allow async relay command execution
        for (int i = 0; i < 50 && !closeRequested; i++)
        {
            await Task.Delay(20);
        }

        // Assert
        Assert.True(closeRequested);
        Assert.True(closeSuccess);
        Assert.NotNull(repo.LastSaved);
        Assert.Equal("Deploy Bot", repo.LastSaved.Name);
        Assert.Equal("deploy", repo.LastSaved.Username);
        Assert.True(repo.LastSaved.SupportedProtocols.HasFlag(ProtocolType.SSH));
    }
}
