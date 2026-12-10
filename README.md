# Valet Xcaret Arte v0.5.5 Local Experimental

Edición nativa de Windows x64. Conserva la interfaz WinForms 0.5.4 del commit
[1709270](https://github.com/Moeees/HOTEL-XCARET-ARTE/commit/1709270d203a708c1e8f8a5f62b93c4bfe6fd744)
y ejecuta la lógica de valet y seguridad en C# dentro de la aplicación. Las estaciones de trabajo
y la conexión entre equipos pertenecen a la edición empresarial.

## Primer acceso

1. Abra **Valet Xcaret Arte Local Experimental** y elija **Configurar administrador**.
2. Establezca la contraseña inicial de la cuenta `1`. Al iniciar sesión por primera vez,
   el programa le pedirá una contraseña distinta de al menos 12 caracteres.
3. En **Usuarios**, configure la recuperación autorizada y guarde en lugar seguro la
   contraseña inicial de `0000`, que se muestra una sola vez. Al primer acceso con
   esa cuenta, elija su contraseña definitiva. Desde `0000` puede restablecer la
   contraseña de `1` en **Usuarios**.
4. Active TOTP en **Verificación en dos pasos**. Tras activarla, espere un código
   nuevo para volver a iniciar sesión. Si `0000` restablece a `1`, la cuenta `1`
   debe cambiar su contraseña temporal y configurar TOTP de nuevo.
5. En **Configurar**, registre los cajones de prueba antes de guardar la primera entrada.

## Datos y compilación

El almacén se encuentra en `%APPDATA%\ValetXcaretExperimental`. Valet escribe
un archivo temporal y reemplaza el JSON con una copia de la revisión anterior.
Si el JSON principal se corrompe, la aplicación informa al restaurar ese respaldo.
La desinstalación conserva el almacén experimental. Use el mismo perfil de Windows
para acceder a las claves TOTP, protegidas con DPAPI para ese perfil.

Las pruebas de integración se ejecutan con `dotnet run --project tests/Valet.Tests.csproj -c Release`.
El flujo **Valet v0.5.5 Local Experimental** compila para Windows x64 con .NET 8 autocontenido,
firma con Authenticode SHA-256, comprueba ambos archivos y publica el artefacto en GitHub Actions.
La firma del certificado autofirmado permite verificar el origen y la integridad del paquete.
La aceptación en Smart App Control depende de la política y reputación de Windows.


### Reutilizar el certificado de firma

`VALET_SIGN_PFX` debe contener el PFX privado existente como Base64 y
`VALET_SIGN_PASSWORD` debe contener la contraseña de exportación de ese PFX. Si
GitHub Actions indica que no puede importar el PFX, puede actualizar el primer
secreto desde el equipo que conserva el archivo, usando GitHub CLI autenticado.

```powershell
$archivo = Read-Host 'Ruta completa al PFX existente'
[Convert]::ToBase64String([IO.File]::ReadAllBytes($archivo)) |
  gh secret set VALET_SIGN_PFX --repo Moeees/Prueba-de-Xcaret
```

Después, vuelva a ejecutar el flujo de GitHub Actions. Mantenga el PFX y la contraseña
en el equipo autorizado. El paquete de entrega solo incluye el certificado público.
