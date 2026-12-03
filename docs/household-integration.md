# Persistent Household grants

Register the exact Beast Vault callback in `HOUSEHOLD_REDIRECT_URIS` and link the
account from Household. Beast Vault confirms consent under the normal user session;
the one-time code is exchanged with PKCE S256 at
`POST /api/integrations/household/v1/token`.

Household can pass `persistentRefreshGrant: true` during code exchange or when
renewing an unexpired grant. A true response flag means the refresh credential
does not expire by time and stays the same on retries. Access tokens remain
short-lived and restricted to the saved user and scopes. `refreshExpiresIn`
continues to report the legacy duration. Without opt-in, new refresh tokens keep
their existing expiry and rotation. An expired or revoked grant needs fresh consent.

Disconnecting in Household calls the provider's idempotent `/revoke` endpoint.
The provider persists only hashes of integration credentials. Read, download,
favorite and notes scopes are separate; a Household grant cannot read other
users' files or use Beast Vault's normal administration endpoints.

## En español

Registra en `HOUSEHOLD_REDIRECT_URIS` la URI de retorno exacta y vincula la cuenta
desde Household. El permiso persistente no caduca por tiempo, pero se puede
revocar. El acceso sigue limitado al usuario y a los permisos aceptados, con
credenciales temporales. Si una autorización ya venció, vincula una vez más.
