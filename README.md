# Zona Cero: Renacer

Juego de gestión de colonias con progresión incremental, para PC. Diriges una expedición que devuelve la vida a una zona contaminada.

**Estado:** prototipo jugable del primer sector (fase 1 de 5), con tres dificultades, tutorial opcional, misiones, llegada en helicóptero, científicos especializados, interiores que se amueblan, sol, viento y cables, minas, enfermedades, lluvia radiactiva, saqueadores, alerta general, refuerzos, hitos que el Estado premia con puntos, helicópteros de suministros y edificios avanzados.

## Jugar desde el código

Hacen falta [Godot 4.8 .NET](https://godotengine.org/download) y el SDK de .NET 10.

1. Abre `game/project.godot` con Godot.
2. Pulsa F5.

## Comprobar y exportar

```powershell
powershell -ExecutionPolicy Bypass -File verify.ps1 -Export
```

Compila, pasa los tests, juega una partida de prueba y deja el ejecutable en `build/windows/`. Para exportar se necesitan las plantillas de exportación de Godot 4.8 .NET.

## Documentación

- [Diseño, fórmulas y decisiones](docs/DISENO.md)
- [Guía para trabajar en el código](CLAUDE.md)
