using System.Globalization;
using System.Security.Cryptography;

namespace Valet;

public sealed partial class ValetService : IDisposable
{
    private const string Admin = "admin";
    private const string Employee = "employee";
    private readonly JsonStore store;
    private readonly Func<string, string> protectOtp;
    private readonly Func<string, string> unprotectOtp;
    private readonly TimeProvider clock;
    private readonly object gate = new();
    private string? signedInId;
    private DateTimeOffset expiresAt;
    private string? pendingOtpSecret;

    public ValetService(string directory, Func<string, string> protectOtp,
        Func<string, string> unprotectOtp, TimeProvider? clock = null)
    {
        store = new JsonStore(directory);
        this.protectOtp = protectOtp;
        this.unprotectOtp = unprotectOtp;
        this.clock = clock ?? TimeProvider.System;
    }

    public bool RequiresSetup { get { lock (gate) return store.Current.Accounts.Count == 0; } }
    public bool RestoredBackup => store.RestoredBackup;
    private DateTimeOffset Now => clock.GetUtcNow();
    private string Timestamp => Now.ToString("O", CultureInfo.InvariantCulture);

    public void Setup(string password)
    {
        lock (gate)
        {
            Require(store.Current.Accounts.Count == 0, "La configuración inicial ya se completó.");
            var next = store.Copy();
            next.Accounts.Add(NewAccount("1", "Administrador del sistema", Admin, password));
            Audit(next, "1", "1", "Crear cuenta principal");
            store.Commit(next);
        }
    }

    public LoginResult Login(string code, string password, string? replacement = null, string? otp = null)
    {
        lock (gate)
        {
            Require(signedInId is null, "Cierre la sesión actual antes de iniciar otra.");
            var next = store.Copy();
            if (next.LoginFailures.RemoveAll(at => at <= Now.AddMinutes(-1)) > 0)
                store.Commit(next);
            Require(next.LoginFailures.Count < 20, "Demasiados intentos. Espere un minuto.");
            Require(password.Length is > 0 and <= 256, "Contraseña inválida.");
            var account = next.Accounts.Find(account => account.Code == code && !account.Disabled);
            if (account is null)
            {
                _ = Derive(password, new byte[24]);
                throw RecordFailedLogin("Usuario o contraseña incorrectos.");
            }
            if (!Matches(account, password))
                throw RecordFailedLogin("Usuario o contraseña incorrectos.");

            long lastOtp = account.LastOtp;
            if (account.ProtectedOtp is not null)
            {
                if (string.IsNullOrEmpty(otp))
                    return new(LoginStep.Otp);
                var verified = Totp.Verify(unprotectOtp(account.ProtectedOtp), otp, Now, account.LastOtp);
                if (verified is null)
                    throw RecordFailedLogin("Código de verificación inválido o usado.");
                lastOtp = verified.Value;
            }

            if (account.MustChange && string.IsNullOrEmpty(replacement))
                return new(LoginStep.ChangePassword);
            next = store.Copy();
            var updated = account with { LastOtp = lastOtp };
            if (account.MustChange)
            {
                Require(replacement != password, "La nueva contraseña debe ser distinta de la inicial.");
                updated = WithPassword(updated, replacement!) with { MustChange = false };
                Audit(next, account.Id, account.Id, "Cambiar contraseña inicial");
            }

            if (updated != account)
            {
                Replace(next, updated);
                store.Commit(next);
            }
            signedInId = updated.Id;
            expiresAt = Now.AddHours(8);
            return new(LoginStep.SignedIn, updated.View);
        }
    }

    private InvalidOperationException RecordFailedLogin(string message)
    {
        var next = store.Copy();
        next.LoginFailures.Add(Now);
        store.Commit(next);
        return new(message);
    }

    public void Logout()
    {
        lock (gate)
        {
            signedInId = null;
            pendingOtpSecret = null;
        }
    }

    public UserView CurrentUser()
    {
        lock (gate) return Actor().View;
    }

    private Account Actor(bool admin = false)
    {
        var account = store.Current.Accounts.Find(account => account.Id == signedInId && !account.Disabled);
        if (account is null || Now >= expiresAt)
        {
            Logout();
            throw new SessionExpiredException();
        }
        Require(!admin || account.Role == Admin, "Permiso administrativo requerido.");
        return account;
    }

    public UserView[] Users()
    {
        lock (gate)
        {
            Actor(admin: true);
            return store.Current.Accounts.Select(account => account.View).ToArray();
        }
    }

    public AccountAudit[] AccountHistory()
    {
        lock (gate)
        {
            Actor(admin: true);
            return store.Current.Audit.ToArray();
        }
    }

    public void CreateUser(string code, string displayName, string password, string role)
    {
        lock (gate)
        {
            var actor = Actor(admin: true);
            var next = store.Copy();
            ValidateUser(next, code, displayName);
            Require(role is Admin or Employee, "Rol inválido.");
            next.Accounts.Add(NewAccount(code, displayName.Trim(), role, password));
            Audit(next, actor.Id, code, "Crear usuario");
            store.Commit(next);
        }
    }

    public void RenameUser(string id, string code, string displayName)
    {
        lock (gate)
        {
            var actor = Actor(admin: true);
            var target = Target(id);
            Require(!target.Protected, "Cuenta principal protegida.");
            var next = store.Copy();
            ValidateUser(next, code, displayName, id);
            Replace(next, target with { Code = code, DisplayName = displayName.Trim() });
            Audit(next, actor.Id, id, "Modificar usuario");
            store.Commit(next);
            Revoke(id);
        }
    }

    public void ResetPassword(string id, string password)
    {
        lock (gate)
        {
            var actor = Actor(admin: true);
            var target = Target(id);
            Require(!target.Recovery && (!target.Root || actor.Recovery), "Cuenta protegida. Solo 0000 puede restablecer la contraseña de 1.");
            Require(!Matches(target, password), "La nueva contraseña debe ser distinta.");
            var updated = WithPassword(target, password) with { MustChange = true };
            if (target.Root)
                updated = updated with { ProtectedOtp = null, LastOtp = 0 };
            var next = store.Copy();
            Replace(next, updated);
            Audit(next, actor.Id, id, "Restablecer contraseña");
            store.Commit(next);
            Revoke(id);
        }
    }

    public string CreateRecovery(string password)
    {
        lock (gate)
        {
            var actor = Actor(admin: true);
            Require(actor.Root && Matches(actor, password), "Requiere la cuenta 1 y su contraseña actual.");
            Require(!store.Current.Accounts.Any(account => account.Recovery), "La recuperación ya está configurada.");
            var credential = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            var next = store.Copy();
            next.Accounts.Add(NewAccount("0000", "Recuperación administrativa", Admin, credential));
            Audit(next, actor.Id, "0000", "Activar recuperación autorizada");
            store.Commit(next);
            return credential;
        }
    }

    public void SetDeletePermission(string id, bool allowed)
    {
        lock (gate)
        {
            var actor = Actor(admin: true);
            var target = Target(id);
            Require(actor.Protected && !target.Protected && target.Role == Admin, "Permiso reservado a las cuentas 1 y 0000.");
            var next = store.Copy();
            Replace(next, target with { CanDelete = allowed });
            Audit(next, actor.Id, id, allowed ? "Conceder permiso de baja" : "Revocar permiso de baja");
            store.Commit(next);
            Revoke(id);
        }
    }

    public void DisableUser(string id)
    {
        lock (gate)
        {
            var actor = Actor(admin: true);
            var target = Target(id);
            Require(actor.Protected || actor.CanDelete, "No tiene permiso de baja.");
            Require(!target.Protected && target.Id != actor.Id, "Cuenta principal o propia protegida.");
            var next = store.Copy();
            Replace(next, target with { Disabled = true, CanDelete = false });
            Audit(next, actor.Id, id, "Dar de baja");
            store.Commit(next);
            Revoke(id);
        }
    }

    public string GenerateOtpSecret(string password)
    {
        lock (gate)
        {
            var actor = Actor();
            CheckOtpEnrollment(actor, password);
            pendingOtpSecret = Totp.NewSecret();
            return pendingOtpSecret;
        }
    }

    public void EnableOtp(string password, string code)
    {
        lock (gate)
        {
            var actor = Actor();
            CheckOtpEnrollment(actor, password);
            var secret = pendingOtpSecret ?? throw new InvalidOperationException("Genere primero la clave de configuración.");
            var step = Totp.Verify(secret, code, Now, 0)
                ?? throw new InvalidOperationException("Código de verificación inválido.");
            var next = store.Copy();
            Replace(next, actor with { ProtectedOtp = protectOtp(secret), LastOtp = step });
            Audit(next, actor.Id, actor.Id, "Activar verificación en dos pasos");
            store.Commit(next);
            Logout();
        }
    }

    private static void CheckOtpEnrollment(Account actor, string password)
    {
        Require(actor.ProtectedOtp is null, "La verificación en dos pasos ya está activada.");
        Require(Matches(actor, password), "Contraseña incorrecta.");
    }

    private void Revoke(string id)
    {
        if (id == signedInId)
            Logout();
    }

    private Account Target(string id) =>
        store.Current.Accounts.Find(account => account.Id == id && !account.Disabled)
        ?? throw new InvalidOperationException("Usuario inexistente o dado de baja.");

    private void Audit(State state, string actor, string target, string action) =>
        state.Audit.Add(new(Timestamp, actor, target, action));

    private static void Replace(State state, Account account) =>
        state.Accounts[state.Accounts.FindIndex(previous => previous.Id == account.Id)] = account;

    private static void ValidateUser(State state, string code, string displayName, string? previousId = null)
    {
        Require(code.Length is >= 2 and <= 12 && code.All(char.IsAsciiDigit) && code != "0000",
            "Introduzca una clave de 2 a 12 dígitos que no esté reservada.");
        Require(displayName.Trim().Length is >= 2 and <= 120, "Introduzca un nombre de 2 a 120 caracteres.");
        Require(!state.Accounts.Any(account => account.Id != previousId && (account.Id == code || account.Code == code)),
            "La clave ya existe o está reservada.");
    }

    private static Account NewAccount(string id, string name, string role, string password) =>
        WithPassword(new(id, id, name, role, "", ""), password);

    private static Account WithPassword(Account account, string password)
    {
        Require(password.Length is >= 12 and <= 256, "La contraseña debe tener de 12 a 256 caracteres.");
        var salt = RandomNumberGenerator.GetBytes(24);
        return account with { Salt = Convert.ToHexString(salt), Hash = Convert.ToHexString(Derive(password, salt)) };
    }

    private static bool Matches(Account account, string password) =>
        password.Length <= 256 && CryptographicOperations.FixedTimeEquals(
            Derive(password, Convert.FromHexString(account.Salt)), Convert.FromHexString(account.Hash));

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, 600_000, HashAlgorithmName.SHA256, 32);

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    public void Dispose()
    {
        lock (gate)
        {
            Logout();
            store.Dispose();
        }
    }
}
