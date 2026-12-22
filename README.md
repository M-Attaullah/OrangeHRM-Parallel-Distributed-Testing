# 🚀 Parallel and Distributed Test Case Execution Framework for OrangeHRM

A C# semester project for **Parallel and Distributed Computing (PDC)**. It executes the same functional Selenium test suite sequentially, in parallel using the Task Parallel Library (TPL), and across MPI worker processes. A local dashboard visualizes real runner events and compares measured performance.

## 👥 Team Members

- **Muhammad Attaullah** (233665)
- **Muhammad Waleed Qasim** (233694)
- **Muhammad Muqadas Ali** (233671)

## 🎯 Problem and Objectives

Sequential software test execution can take considerable time as a test suite grows. This framework investigates how independent tests can be distributed among available workers while preserving correctness.

- Automate 30 functional test cases.
- Establish a sequential execution baseline.
- Implement parallel execution using C# TPL.
- Implement message-passing execution using MPI.NET and MS-MPI on Windows.
- Compare runtime, speedup, efficiency and scalability using measured results.

## 🖥️ Application Under Test

The framework provides two distinct targets:

- **Private OrangeHRM lab:** Use a local, authorized OrangeHRM installation with a suitable test account, relevant modules enabled, and a configured Leave Period and test data.
- **Local practice fixture:** A lightweight Python test double for validating the framework and dashboard without an OrangeHRM installation. It is not OrangeHRM and its timings must not be reported as OrangeHRM measurements.

> ⚠️ **Important:** The public shared OrangeHRM demo is not supported. Never commit real credentials or employee data.

### 🧪 Test Suite

| Module | Test IDs | Count |
|---|---|---:|
| Login and recovery | 1–6 | 6 |
| Logout | 7 | 1 |
| Dashboard | 8–10 | 3 |
| Admin | 11–15 | 5 |
| PIM | 16–20 | 5 |
| Leave | 21–26 | 6 |
| Time | 27 | 1 |
| Recruitment | 28–29 | 2 |
| My Info | 30 | 1 |
| **Total** | **1–30** | **30** |

The cases test page access, forms, search filters, empty-field validation, navigation and other expected functional behavior. They avoid creating, modifying or deleting employee records.

## 🏗️ Execution Architecture

```mermaid
flowchart TD
    A[Select target, test count and workers] --> B[Load same test catalog]
    B --> C[Sequential: foreach]
    B --> D[TPL: Parallel.For]
    B --> E[MPI: rank 0 coordinator]
    E --> F[MPI worker ranks]
    C --> G[Selenium WebDriver]
    D --> G
    F --> G
    G --> H[Authorized test application]
    H --> I[Collect and verify results]
    I --> J[CSV and JSON reports plus dashboard metrics]
```

| Execution mode | Algorithm | Coordination |
|---|---|---|
| Sequential | Execute selected test cases in order on one browser lane | Next test starts after the previous test |
| TPL | Static Round Robin across independent browser lanes using `Parallel.For` | Separate result slots; join after all lanes finish |
| MPI | Static Round Robin across worker ranks using a master-worker model | Rank 0 sends test IDs and receives worker result arrays |

### 🧩 How It Works

- **Task decomposition:** For a zero-based test index `i` and `W` active workers, the assignment is `i % W`.
- **MPI coordination:** MPI rank 0 coordinates and ranks 1 through W execute tests.
- **Browser isolation:** Each worker has its own browser session, and the browser cookies are reset before each test.
- **Correctness verification:** The runner sorts results by test ID and rejects missing or duplicated IDs.

This project implements static scheduling, not dynamic work stealing or a custom browser automation library.

## 🛠️ Technologies

- C# and .NET 8
- Selenium WebDriver and Selenium Support (4.55.0)
- Task Parallel Library (TPL)
- MPI.NET 1.4.0 and Microsoft MPI runtime (Windows)
- Python 3.8+ standard library (local launcher and practice fixture)
- HTML, CSS and JavaScript (live dashboard)
- Google Chrome / compatible ChromeDriver
- Stopwatch (wall-time measurement)

## ⚙️ Getting Started on Windows x64

### 📋 Prerequisites

- Windows 10/11 x64
- Google Chrome
- Python 3.8 or newer
- Microsoft MPI runtime for MPI mode: [MS-MPI](https://learn.microsoft.com/en-us/message-passing-interface/microsoft-mpi)
- Internet access for initial Selenium Manager driver discovery, or a locally installed compatible ChromeDriver

### 📦 Option A: Run the Packaged Release

1. Download the Windows x64 release ZIP, if provided separately, and extract **all** files.
2. Double-click `START_VISUALIZER.cmd`.
3. Keep the command window open and open `http://127.0.0.1:8768/visualizer.html` in Chrome if it does not open automatically.
4. Select **Local practice fixture** for a smoke test, **Sequential only**, and 10 test cases.
5. Click **Run live tests**. Once it works, try TPL and MPI.

> ℹ️ **Note:** The packaged release includes the published .NET Windows runner. It does not require restoring NuGet packages. A matching ChromeDriver and the installed MS-MPI runtime are still required for their respective functionality.

### 🔨 Option B: Build from Source

The generated `runner-win-x64/` directory is intentionally ignored by Git; a source-only checkout must be built before using the Windows launcher.

Install the **.NET 8 SDK** and enable NuGet access. From the repository root in PowerShell:

```powershell
dotnet publish .\src\OrangePdc.csproj -c Release -r win-x64 --self-contained true -o .\runner-win-x64
```

Verify that the publish directory contains the following files (the launcher checks for these):

- `OrangePdc.exe` and its runtime files
- Selenium dependencies
- `MPI.dll`
- `selenium-manager.exe`

If the installed Selenium package places its manager executable in a subdirectory, copy the Windows manager executable to the publish directory root. Start `START_VISUALIZER.cmd` from the repository root.

To use a matching local ChromeDriver instead of automatic driver discovery, set its path in the terminal **before** opening the launcher:

```powershell
$env:PDC_CHROMEDRIVER = "C:\path\to\chromedriver.exe"
.\START_VISUALIZER.cmd
```

### 🔐 Run Against Your Own OrangeHRM Instance

Start and configure your local OrangeHRM instance first. Supply credentials through environment variables in the terminal that starts the launcher; replace the example strings with your own lab account and do not save them in source code or show them in a video.

```powershell
$env:PDC_USERNAME = "your-lab-username"
$env:PDC_PASSWORD = "your-lab-password"
.\START_VISUALIZER.cmd
```

1. Choose **Private OrangeHRM lab**.
2. Enter its loopback base URL (for example, `http://127.0.0.1:8080`).
3. Select the workload and execution mode.
4. Start the tests.

> ℹ️ The dashboard only accepts loopback lab URLs.

## 📊 Performance Evaluation

Run **All three modes** with identical case selections for each comparison. Use headless execution consistently for benchmarks; keep the target, dataset, machine, browser and worker configuration unchanged between comparable runs.

Suggested experiment:

1. Warm up the test environment with a small run.
2. Test 10, 20 and 30 cases using the same fixed worker count.
3. Test a fixed 30-case suite with 1, 2 and 4 workers to study scalability.
4. Repeat each configuration at least three times and record the median measured runtime.
5. Check the exported results against the same test IDs and expected outcomes before interpreting timing.

| Metric | Formula |
|---|---|
| Runtime | Measured runner wall time in seconds |
| Speedup | Sequential runtime / parallel or MPI runtime |
| Efficiency | Speedup / active browser workers × 100% |
| Throughput (optional, calculate separately) | Executed tests / runtime |

### ⏱️ Measurement Rules

- **Included:** Execution, browser setup and disposal, and scheduling/collection overhead within each timed mode.
- **Excluded:** Preceding runner startup, MPI initialization, and subsequent report-file writing.
- **MPI efficiency:** Uses active browser workers, excluding the coordinator; total launched ranks equal workers + 1.

The dashboard displays comparative speedup and efficiency only when all three modes complete the same selected test IDs with passing outcomes. Real performance depends on browser overhead, CPU and memory resources, network/application response times, and load imbalance. Faster parallel execution is not guaranteed.

### 📈 Results

After every live run, the following files are written under a new timestamped directory in `results/`:

- CSV reports
- JSON reports
- Execution logs

> ⚠️ Use actual measured results and screenshots in the project report and demonstration. Do not treat incomplete runs as successful benchmarks.

## 📁 Repository Structure

```text
OrangeHRM_PDC/
├── README.md
├── .gitignore
├── START_VISUALIZER.cmd
├── visualizer.html
├── src/
│   ├── OrangePdc.csproj
│   ├── Program.cs
│   ├── Cases.cs
│   ├── BrowserSession.cs
│   ├── MpiSession.cs
│   ├── DemoEvents.cs
│   ├── mpi_bridge.c
│   ├── runner.py
│   └── fixture.py
└── licenses/
```

- `Program.cs`: execution modes, decomposition, timing and result aggregation.
- `Cases.cs`: the 30 functional Selenium case definitions.
- `BrowserSession.cs`: browser initialization and expected-result checks.
- `MpiSession.cs`: MPI point-to-point messaging.
- `DemoEvents.cs`: synchronized live event logging.
- `runner.py`: local launcher, invocation and result-file management.
- `fixture.py`: optional local practice application.
- `visualizer.html`: live test progress and performance comparison.

Generated binaries belong in a separate release package; `bin/`, `obj/`, `runner-win-x64/`, local credentials and `results/` should stay out of source control.

## ⚠️ Limitations

- A local MPI run demonstrates process-based parallelism and message passing. Multi-computer distributed execution requires additional MPI/network configuration and is not demonstrated by a local run alone.
- Browser-based tests consume CPU and memory; more workers may not always improve runtime.
- Static scheduling can leave workers idle when test durations differ.
- Actual OrangeHRM results depend on its version, permissions and configuration.
- The practice fixture is a validation aid, not a substitute for testing OrangeHRM.

## 🛟 Troubleshooting

- **Missing `msmpi.dll` or `mpiexec`:** Install the Microsoft MPI runtime and restart the launcher.
- **ChromeDriver cannot start:** Confirm Chrome is installed and use a compatible driver through `PDC_CHROMEDRIVER`.
- **Missing published runner:** Extract the complete release ZIP or publish the project using Option B.
- **Blocked or failed tests:** Open **Live runner logs** and inspect the saved mode logs. Check the target URL, lab credentials, module permissions and application configuration.
- **No speedup visible:** Select All three modes and ensure every selected case passes on all three execution modes.

## 📚 References

- [Selenium documentation](https://www.selenium.dev/documentation/)
- [Microsoft Task Parallel Library](https://learn.microsoft.com/dotnet/standard/parallel-programming/task-parallel-library-tpl)
- [MPI.NET](https://github.com/jmp75/MPI.NET)
- [Microsoft MPI](https://learn.microsoft.com/en-us/message-passing-interface/microsoft-mpi)
- [OrangeHRM](https://www.orangehrm.com/)

Third-party notices included with the distribution are available in the `licenses/` directory.
