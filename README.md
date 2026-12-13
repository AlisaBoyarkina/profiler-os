# profiler-os — CPU-профайлер для .NET

Учебный проект: профайлер запускает **внешнюю** программу-обработчик, снимает
статику процессора и динамику его загрузки и отдаёт данные оркестратору.
Ответ на вопрос «почему одна и та же программа на одном ПК быстрая, а на
другом — медленная» строится на сравнении этих метрик.

Проект работает на **macOS (ARM64)** и **Windows (x64/x86)**, .NET 9.

## Архитектура — модульный монолит

```
src/
├── Profiler.Core/          общие модели: RunReport, CpuSample, CpuStaticInfo,
│                           EnvironmentInfo, CpuMath, JsonReport
├── Profiler.Cpu/           ProcessCpuSampler — динамика CPU целевого процесса
├── Profiler.Host/          запуск внешней программы, PID/handle, stdout/stderr
├── Profiler.Mac/           MacMetricsSource + MacCpuInfoSource (sysctl)
├── Profiler.Windows/       WindowsMetricsSource + WindowsCpuInfoSource (Win32)
├── Profiler.Cli/           CLI: run <path> или старые нагрузки
├── Profiler.Orchestrator/  читает JSON, строит SVG-графики и summary.csv
├── Handlers.Common/        общая вычислительная работа обработчиков
├── Handlers.SingleThread/  однопоточный обработчик
└── Handlers.MultiThread/   многопоточный обработчик
```

Ключевое разделение:

- **сбор** метрик не знает, куда они пойдут;
- **вывод** (JSON/CSV/консоль) не знает, откуда взялись числа;
- **оркестратор** не знает, как устроен профайлер, — он читает только JSON.

## Что собирает CPU-модуль

### Статические характеристики

| Метрика | macOS | Windows |
|---|---|---|
| Модель / производитель | `sysctl machdep.cpu.brand_string`, `machdep.cpu.vendor` | реестр `ProcessorNameString`, `VendorIdentifier` |
| Физические / логические ядра | `hw.physicalcpu`, `hw.logicalcpu` | `GetLogicalProcessorInformation`, `Environment.ProcessorCount` |
| Базовая частота | `hw.cpufrequency` | реестр `~MHz` |
| Кэш L1/L2/L3 | `hw.l1icachesize`, `hw.l2cachesize`, `hw.l3cachesize` | `GetLogicalProcessorInformation` |
| Архитектура | `RuntimeInformation.OSArchitecture` | то же |
| Фичи | `hw.optional.avx*`, `neon` | — |

### Динамические метрики целевого процесса

| Метрика | Источник |
|---|---|
| `TotalCpuSeconds` | `Process.TotalProcessorTime` — сумма CPU-времени всех потоков |
| `UserCpuSeconds` | `Process.UserProcessorTime` |
| `PrivilegedCpuSeconds` | `Process.PrivilegedProcessorTime` |
| `CpuPercent` | `Δcpu / Δwall / N * 100` |
| `ThreadCount` | `Process.Threads` |
| `Threads[]` | `ProcessThread.TotalProcessorTime`, `ThreadState` |
| `WorkingSetBytes` | `Process.WorkingSet64` |
| `PrivateBytes` | `Process.PrivateMemorySize64` |
| `EnvironmentInfo` | ОС, версия, .NET, архитектура, число CPU, страница, машина |

> **Важно:** `CpuPercent` нормализован: **100 % = все логические процессоры**.
> Одно полностью занятое ядро на 10-ядерной машине — это **10 %**.
> `TotalCpuSeconds` — это сумма потоков, она может быть больше wall-clock.

## Быстрый старт

```bash
cd profiler-os
dotnet build -c Release
dotnet test -c Release
```

### 1. Собрать обработчики

```bash
dotnet build -c Release src/Handlers.SingleThread
dotnet build -c Release src/Handlers.MultiThread
```

Проверить вручную:

```bash
./src/Handlers.SingleThread/bin/Release/net9.0/Handlers.SingleThread --size 5000000 --repeat 2
./src/Handlers.MultiThread/bin/Release/net9.0/Handlers.MultiThread   --size 5000000 --repeat 2
```

Оба печатают JSON: `mode`, `size`, `repeat`, `elapsedMs`, `cpuMs`, `checksum`.
`checksum` не зависит от порядка обхода, поэтому одно- и многопоточная версии
должны дать одинаковое число.

### 2. Запустить профайлер на обработчике

macOS/Linux:

```bash
./src/Profiler.Cli/bin/Release/net9.0/profiler-os run \
  ./src/Handlers.SingleThread/bin/Release/net9.0/Handlers.SingleThread \
  --interval 100 --output single.json -- --size 5000000 --repeat 2
```

Windows:

```powershell
src\Profiler.Cli\bin\Release\net9.0\profiler-os.exe run `
  src\Handlers.SingleThread\bin\Release\net9.0\Handlers.SingleThread.exe `
  --interval 100 --output single.json -- --size 5000000 --repeat 2
```

Можно передать `.dll` — профайлер сам запустит `dotnet <dll>`:

```bash
profiler-os run ./src/Handlers.SingleThread/bin/Release/net9.0/Handlers.SingleThread.dll ...
```

### 3. Построить графики оркестратором

```bash
./src/Profiler.Orchestrator/bin/Release/net9.0/profiler-orchestrator single.json charts
```

Появятся:

- `charts/cpu.svg` — загрузка CPU;
- `charts/threads.svg` — число потоков;
- `charts/memory.svg` — рабочий набор;
- `charts/threads_cpu.svg` — CPU-время по потокам;
- `charts/summary.csv` — сводка;
- `charts/report.html` — всё вместе.

## Пример результатов (Apple M4, 10 логических CPU, .NET 9)

| Прогон | Wall-clock | CPU-время | Средняя загрузка | Пик потоков |
|---|---|---|---|---|
| `Handlers.SingleThread` | 1,524 с | 1,434 с | 10,0 % | 8 |
| `Handlers.MultiThread` | 1,355 с | 11,354 с | 90,7 % | 19 |

Внутренние замеры обработчиков (после прогрева):

| Обработчик | `elapsedMs` | `cpuMs` | checksum |
|---|---|---|---|
| single | 941,9 | 942,4 | −4865284052972569490 |
| multi | 848,4 | 7997,4 | −4865284052972569490 |

Что это показывает:

- многопоточная версия заняла **11,354 с CPU за 1,355 с wall-clock** — в
  среднем около 8,4 ядра;
- `cpuMs` обработчика (7997 мс) меньше `CPU-времени` профайлера (11354 мс),
  потому что профайлер включает **старт .NET, JIT и прогревочный проход**;
- разница `wall-clock` профайлера и `elapsedMs` обработчика — это не только
  «задержка запуска»: это старт/JIT/прогрев/останов, то есть разные границы
  измерения.

## Как отвечать на вопрос «почему быстро/медленно»

1. Запустить **один и тот же** бинарник на двух ПК с одинаковым входом.
2. Снять `EnvironmentInfo` + `CpuStaticInfo`: модель, ядра, частоты, кэш, ОС.
3. Снять динамику: `wall-clock`, `CPU-время`, `CpuPercent`, потоки.
4. Сравнить:
   - однопоточная версия: частота, IPC, кэш, JIT;
   - многопоточная: число ядер, SMT, turbo/thermal, память, NUMA;
   - среда: ОС, .NET, драйверы, power plan, фон.
5. Сделать 5–10 прогонов, брать медиану/p95, а не один замер.

`Profiler.Orchestrator` строит графики по JSON — их можно приложить к отчёту.

## JSON-схема

```json
{
  "schemaVersion": 1,
  "runId": "…",
  "environment": {
    "osDescription": "…",
    "osVersion": "…",
    "frameworkDescription": ".NET 9.0.8",
    "processArchitecture": "Arm64",
    "osArchitecture": "Arm64",
    "processorCount": 10,
    "is64BitOperatingSystem": true,
    "systemPageSize": 16384,
    "machineName": "…",
    "userName": "…"
  },
  "staticCpu": {
    "name": "Apple M4",
    "vendor": "Apple",
    "architecture": "Arm64",
    "physicalCores": 10,
    "logicalProcessors": 10,
    "baseFrequencyMHz": null,
    "maxFrequencyMHz": null,
    "l1CacheBytes": 1966080,
    "l2CacheBytes": 4194304,
    "l3CacheBytes": null,
    "features": ["NEON"],
    "source": "sysctl"
  },
  "target": {
    "path": "…",
    "arguments": ["--size", "5000000"],
    "pid": 12345,
    "exitCode": 0,
    "wallClockSeconds": 1.524,
    "cpuSeconds": 1.434,
    "userCpuSeconds": 1.408,
    "privilegedCpuSeconds": 0.026,
    "peakThreadCount": 8,
    "stdOut": "…",
    "stdErr": "…",
    "startedAt": "…",
    "finishedAt": "…"
  },
  "samples": [
    {
      "timestamp": "…",
      "elapsedSeconds": 0.1,
      "totalCpuSeconds": 0.1,
      "userCpuSeconds": 0.09,
      "privilegedCpuSeconds": 0.01,
      "cpuPercent": 10.0,
      "threadCount": 8,
      "workingSetBytes": 12345678,
      "privateBytes": 0,
      "threads": [
        { "id": 123, "cpuSeconds": 0.1, "state": "Running" }
      ]
    }
  ]
}
```

## Старый режим: метрики памяти и страниц

CLI по-прежнему умеет запускать встроенные нагрузки и писать CSV:

```bash
profiler-os sequential 4000000 100 metrics_sequential.csv 5
profiler-os parallel   4000000 100 metrics_parallel.csv   5
profiler-os alloc      4000000 100 metrics_alloc.csv      5
```

Метрики: working set, managed heap, CPU time, потоки, minor/major page faults,
block I/O. Формат CSV не изменился, старые тесты и графики продолжают работать.

## Ограничения

- `CpuPercent` нормализован на все логические процессоры; одно ядро = `100/N %`.
- `PrivateMemorySize64` на macOS может быть 0 — это ограничение платформы.
- Детальные аппаратные счётчики (IPC, cache misses) не снимаются: для них нужен
  ETW/`PerfView` или отдельный сэмплер. Сейчас проект отвечает на вопрос
  «сколько CPU и потоков», а не «какая инструкция тормозит».
- Windows-исходники CPU-статики написаны по документации Win32; первый прогон
  нужно сделать на Windows.
- `Process.Handle` есть только на Windows; на macOS используется PID.

## Тесты

```bash
dotnet test -c Release
```

132 теста: инварианты снимков, CSV, `CpuMath`, JSON round-trip, разбор
аргументов `run`, `ProcessCpuSampler`, запуск внешнего процесса, macOS-статика.
