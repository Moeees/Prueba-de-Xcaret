using Valet;

var directory = Path.Combine(Path.GetTempPath(), "valet-tests-" + Guid.NewGuid().ToString("N"));
var clock = new TestClock();
string TestPassword() => Guid.NewGuid().ToString("N");
string initial = TestPassword(), rootPassword = TestPassword(), resetPassword = TestPassword();
string employeeInitial = TestPassword(), employeePassword = TestPassword();
string adminInitial = TestPassword(), adminPassword = TestPassword(), recoveryPassword = TestPassword();
string recoveryCredential;
string secondId;
try
{
    using (var valet = Open())
    {
        Check(valet.RequiresSetup);
        valet.Setup(initial);
        Check(!valet.RequiresSetup);
        Reject(() => valet.Setup(initial), "inicial");
        Reject(() => valet.ReadParking(), "sesión");
        SignInWithChange(valet, "1", initial, rootPassword);
        var root = valet.Users().Single();
        Check(root.Root && root.Code == "1" && root.DisplayName == "Administrador del sistema");
        valet.CreateUser("10", "Empleado de prueba", employeeInitial, "employee");
        valet.CreateUser("20", "Administrador de prueba", adminInitial, "admin");
        Reject(() => valet.CreateUser("0000", "Cuenta reservada", employeeInitial, "admin"), "reservada");
        Reject(() => valet.ResetPassword("1", resetPassword), "protegida");
        Reject(() => valet.DisableUser("1"), "protegida");
        valet.SetDeletePermission("20", true);
        valet.RenameUser("10", "11", "Empleado de prueba editado");
        recoveryCredential = valet.CreateRecovery(rootPassword);
        Check(recoveryCredential.Length == 48);
        Reject(() => valet.CreateRecovery(rootPassword), "configurada");
        valet.AddSpot("a1", "a", "delantero");
        Reject(() => valet.AddSpot("A1", "A", "trasero"), "existe");
        valet.Logout();
        Reject(() => valet.CurrentUser(), "sesión");
        Console.WriteLine("OK: alta inicial, cambio obligatorio, administración y cierre de sesión");

        SignInWithChange(valet, "11", employeeInitial, employeePassword);
        Reject(() => valet.Users(), "administrativo");
        Reject(() => valet.ReadParkingForExport(), "administrativo");
        Reject(() => valet.AddSpot("B1", "B", "trasero"), "administrativo");
        var entry = new Entry("A1", "Auto de prueba", "DEMO", "Verde", "101", "Huésped de prueba", "Sin daños", "");
        Visit? first = null;
        int collisions = 0;
        Parallel.For(0, 5, _ =>
        {
            try { first = valet.RegisterEntry(entry); }
            catch (InvalidOperationException error) when (error.Message.Contains("ocupado"))
            {
                Interlocked.Increment(ref collisions);
            }
        });
        Check(collisions == 4 && first is { folio: "VP-00000001", employee: "10" });
        var firstVisit = first ?? throw new Exception("No se registró la entrada.");
        Reject(() => valet.CancelVisit(firstVisit.id, "Motivo de prueba"), "administrativo");
        valet.RegisterExit(firstVisit.id);
        Reject(() => valet.RegisterExit(firstVisit.id), "activa");
        var second = valet.RegisterEntry(entry);
        Check(second.folio == "VP-00000002" && second.IsActive);
        secondId = second.id;
        var request = valet.RequestCancellation(firstVisit.id, "Motivo de prueba");
        Check(valet.RequestCancellation(firstVisit.id, "Motivo de prueba") == request);
        valet.Logout();
        Console.WriteLine("OK: permisos de empleado, folios, ocupación concurrente, salidas y solicitud");

        SignInWithChange(valet, "20", adminInitial, adminPassword);
        Check(valet.CurrentUser().CanDelete);
        Check(valet.PendingApprovals().Single().Folio == firstVisit.folio);
        valet.ApproveCancellation(request);
        Check(valet.ReadParkingForExport().visits.Single(visit => visit.id == second.id).IsActive);
        Check(valet.CancellationHistory().Single() is { cancelRequester:"10", cancelBy:"20", releasedBy:"10" });
        Reject(() => valet.ApproveCancellation(request), "resolvió");
        valet.DisableUser("10");
        Reject(() => valet.DisableUser("0000"), "protegida");
        valet.Logout();
        Reject(() => valet.Login("11", employeePassword), "incorrectos");

        SignInWithChange(valet, "0000", recoveryCredential, recoveryPassword);
        valet.ResetPassword("1", resetPassword);
        valet.SetDeletePermission("20", false);
        valet.Logout();
        SignInWithChange(valet, "1", resetPassword, rootPassword);
        var secret = valet.GenerateOtpSecret(rootPassword);
        Check(Totp.CodeAt("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", 1) == "287082");
        valet.EnableOtp(rootPassword, Totp.CodeAt(secret, clock.Step));
        Reject(() => valet.CurrentUser(), "sesión");
        Check(valet.Login("1", rootPassword).Step == LoginStep.Otp);
        Reject(() => valet.Login("1", rootPassword, otp: Totp.CodeAt(secret, clock.Step)), "usado");
        clock.Advance(TimeSpan.FromSeconds(30));
        var otp = Totp.CodeAt(secret, clock.Step);
        Check(valet.Login("1", rootPassword, otp: otp).Step == LoginStep.SignedIn);
        valet.Logout();
        Reject(() => valet.Login("1", rootPassword, otp: otp), "usado");
        Console.WriteLine("OK: autorizaciones, auditoría de cancelaciones, baja, recuperación y TOTP");
    }

    using (var valet = Open())
    {
        Check(!valet.RequiresSetup);
        Check(valet.Login("20", adminPassword).Step == LoginStep.SignedIn);
        var snapshot = valet.ReadParkingForExport();
        Check(snapshot.spots.Single().section == "A" && snapshot.visits.Length == 2);
        Check(snapshot.visits.Single(visit => visit.id == secondId).IsActive);
        Check(valet.Users().Single(user => user.Id == "10").Disabled);
        Check(!valet.CurrentUser().CanDelete);
        Check(valet.AccountHistory().Any(evento => evento is { Actor: "0000", Target: "1", Action: "Restablecer contraseña" }));
        Check(valet.AccountHistory().Any(evento => evento is { Actor: "20", Target: "10", Action: "Dar de baja" }));
        Reject(() => Open(), "bloquear");
        clock.Advance(TimeSpan.FromHours(8));
        Reject(() => valet.ReadParking(), "sesión");
        for (int i = 0; i < 20; i++)
            Reject(() => valet.Login("20", TestPassword()), "incorrectos");
    }

    using (var valet = Open())
    {
        Reject(() => valet.Login("20", adminPassword), "intentos");
        clock.Advance(TimeSpan.FromMinutes(1));
        Check(valet.Login("20", adminPassword).Step == LoginStep.SignedIn);
    }

    File.WriteAllText(Path.Combine(directory, "valet-local.json"), "{");
    using (var restored = Open())
    {
        Check(restored.RestoredBackup);
        clock.Advance(TimeSpan.FromMinutes(1));
        Check(restored.Login("20", adminPassword).Step == LoginStep.SignedIn);
        Check(restored.ReadParking().visits.Length == 2);
        Check(File.ReadAllText(Path.Combine(directory, "valet-local.json.previous")) == "{");
    }
    Console.WriteLine("OK: persistencia, auditoría, acceso exclusivo, caducidad, límite de intentos y respaldo");
}
finally
{
    if (Directory.Exists(directory))
        Directory.Delete(directory, recursive: true);
}

ValetService Open() => new(directory, secret => secret, encrypted => encrypted, clock);

static void SignInWithChange(ValetService valet, string code, string old, string replacement)
{
    Check(valet.Login(code, old).Step == LoginStep.ChangePassword);
    Reject(() => valet.ReadParking(), "sesión");
    Check(valet.Login(code, old, replacement).Step == LoginStep.SignedIn);
}

static void Check(bool condition)
{
    if (!condition)
        throw new Exception("La comprobación de integración no se cumplió.");
}

static void Reject(Action operation, string messagePart)
{
    try { operation(); }
    catch (Exception error) when (error is InvalidOperationException or IOException)
    {
        if (error.Message.Contains(messagePart, StringComparison.OrdinalIgnoreCase))
            return;
        throw;
    }
    throw new Exception("Se aceptó una operación que debía rechazarse: " + messagePart);
}

sealed class TestClock : TimeProvider
{
    private DateTimeOffset now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => now;
    public long Step => now.ToUnixTimeSeconds() / 30;
    public void Advance(TimeSpan delta) => now += delta;
}
