# RunAsDate

RunAsDate es una utilidad para sistemas Windows desarrollada en C# que permite **ejecutar o adjuntar procesos bajo una fecha y hora simuladas**, sin modificar el reloj real del sistema operativo.

El proyecto se basa en la **inyección de una DLL especializada** que intercepta funciones de obtención de tiempo del sistema, permitiendo controlar de forma precisa cuándo y cómo se aplica el tiempo falso dentro del proceso objetivo.

## Descripción general

RunAsDate inicia o se adjunta a un proceso existente, inyecta una DLL de manipulación temporal (FakeTime.dll) y controla su comportamiento mediante escritura directa de memoria en el proceso remoto.

El flujo general es:

1. Lanzar o adjuntar un proceso objetivo  
2. Inyectar la DLL de control de tiempo  
3. Esperar opcionalmente un retardo configurable  
4. Activar el modo de tiempo falso  
5. Opcionalmente restaurar el tiempo real luego de un intervalo determinado  

Todo el mecanismo opera exclusivamente a nivel de proceso, sin afectar otros programas ni la configuración global del sistema.

## Arquitectura

El proyecto se compone de los siguientes elementos principales:

### RunAsDate.exe
Aplicación de consola encargada de:
- Interpretar los argumentos de línea de comandos  
- Construir la configuración de tiempo falso  
- Coordinar la ejecución e inyección del proceso  

### Injector
Módulo responsable de:
- Inyección de DLL mediante CreateRemoteThread y LoadLibraryW  
- Resolución de direcciones de símbolos exportados en la DLL  
- Escritura de valores de control directamente en la memoria del proceso remoto  
- Activación y desactivación del modo de tiempo simulado  

### FakeTime.dll
Biblioteca dinámica que:
- Intercepta funciones de tiempo de kernel32.dll  
- Devuelve valores de fecha y hora reales o simulados según la configuración  
- Permite avance progresivo del tiempo y retorno automático al tiempo real  

## Configuración de tiempo

El comportamiento de la simulación se define mediante la estructura FakeTimeConfig, que incluye:

- BaseFileTime: fecha y hora base en formato FILETIME (UTC)  
- Mode: modo de operación (real o simulado)  
- MoveForward: indica si el tiempo simulado avanza progresivamente  
- ReturnAfterSeconds: retorno automático al tiempo real luego de un período  
- ImmediateMode: aplicación inmediata del tiempo falso desde la primera llamada  

## Uso por línea de comandos

Ejemplo básico de ejecución:

```bash
RunAsDate.exe --exePath="C:\Apps\App.exe" --fakeDate="2024-06-01 10:00:00"
```

## Argumentos requeridos

- --exePath  
  Ruta completa al ejecutable objetivo.

- --fakeDate  
  Fecha y hora falsa a aplicar (formatos soportados: YYYY-MM-DD o YYYY-MM-DD HH:MM:SS).

## Argumentos opcionales de control

- --delayBef="<segundos>"  
  Retardo antes de activar el tiempo falso.

- --delayAft="<segundos>"  
  Retardo luego de activar el tiempo falso para volver al tiempo real.

- --returnAfterSeconds="<segundos>"  
  Retorno automático al tiempo real gestionado directamente por la DLL.

## Argumentos opcionales de configuración

- --args="..."  
  Argumentos adicionales para el ejecutable objetivo.

- --workingDir="..."  
  Directorio de trabajo del proceso.

- --moveForward  
  Hace que el tiempo falso avance en paralelo al tiempo real.

- --immediate  
  Aplica la hora falsa desde la primera llamada a las funciones de tiempo.

## Casos de uso previstos

- Pruebas de aplicaciones dependientes de fecha y hora  
- Simulación de vencimientos temporales  
- Ejecución controlada de software heredado  
- Análisis y depuración de lógica basada en tiempo  
- Entornos de testing sin alteración del reloj del sistema  

## Consideraciones de seguridad

- Requiere permisos suficientes para abrir procesos e inyectar DLLs  
- Debe ejecutarse en entornos controlados  
- No modifica la fecha ni la hora del sistema operativo  
- No interfiere con procesos ajenos al objetivo  

## Alcance del proyecto

Este repositorio contiene la aplicación principal RunAsDate y su lógica de inyección.  
La DLL de manipulación temporal es un componente independiente que debe encontrarse en el mismo directorio de ejecución.

## Aviso legal

Este software está destinado a fines legítimos como desarrollo, pruebas y análisis.  
El usuario es responsable de cumplir con las licencias y normativas aplicables.

## Licencia

Uso educativo y experimental. Revisar las licencias de las dependencias de terceros antes de su uso en entornos productivos.
