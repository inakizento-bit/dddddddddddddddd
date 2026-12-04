# LoL Optimizer (fases 1 y 2)

Aplicación de escritorio para Windows (C# / .NET 8 / WPF) de limpieza y mantenimiento enfocada en League of Legends.

## Estado
- Funciona (código escrito, pendiente de primera compilación y prueba en Windows): estructura, interfaz, Limpieza inteligente, Historial.
- No implementado todavía (aparece como "Próximamente" y deshabilitado): Optimización de Windows, League of Legends, Modo Gaming, Red, Monitoreo, Configuración.

## Compilar
1. Instalar .NET 8 SDK.
2. En PowerShell, dentro de esta carpeta: `.\build.ps1`
3. Resultado: `dist\LolOptimizer.exe`

Solo pruebas: `dotnet test tests/LolOptimizer.Tests`

## Seguridad de la limpieza
- Solo se limpian carpetas del catálogo (`CleanCatalog.cs`). Lo que no está ahí nunca se toca.
- `PathGuard` valida cada archivo dos veces (al analizar y justo antes de borrar): carpeta permitida, sin carpetas personales, sin replays/config/Vanguard, sin enlaces simbólicos.
- Primero se analiza (nada se borra), luego se confirma. Existe el modo "Solo simular".
- Todo queda registrado en `%LOCALAPPDATA%\LolOptimizer\logs` (resumen en `operations-*.jsonl`, lista de archivos borrados en `detail-*.txt`).
- Los archivos borrados no se pueden restaurar: son temporales y cachés regenerables.
