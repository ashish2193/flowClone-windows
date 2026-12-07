using FlowClone.Security;

namespace FlowClone.Tests;

/// <summary>Integration test against the real Windows Credential Manager (per-user).</summary>
public class CredentialStoreTests
{
    [Fact]
    public void CredentialManager_RoundTripsAndDeletes()
    {
        var target = "FlowClone/Tests/" + Guid.NewGuid().ToString("N");
        var store = new CredentialSecretStore(target);

        try
        {
            Assert.Null(store.GetApiKey());
            Assert.False(store.HasApiKey());

            store.SetApiKey("sk-or-v1-unit-test-value-000000000");
            Assert.True(store.HasApiKey());
            Assert.Equal("sk-or-v1-unit-test-value-000000000", store.GetApiKey());

            store.DeleteApiKey();
            Assert.Null(store.GetApiKey());
        }
        finally
        {
            store.DeleteApiKey();
        }
    }
}
