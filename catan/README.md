# Back to Basics – CATAN simulation

A headless, seeded, tested CATAN engine (base game for 3–4 players, 5–6 player extension with the 2025
Paired Players rule), heuristic AI players, a neural-network player trained in C# that beats them
(`docs/results/neural_network.txt`), a command-line laboratory, a neural-network training interface
and a simple Unity viewer in which one person can play against 2–5 AIs, trading included. A Windows build
(`CatanVsAI.exe`) opens straight into a game against three of the strongest heuristic AIs, with the network
suggesting your top three moves (keys 1–3).

* How to run everything: [docs/USAGE.md](docs/USAGE.md)
* How it is built: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)
* Rules, with code and tests for each: [docs/RULES_CHECKLIST.md](docs/RULES_CHECKLIST.md)
* What is verified, and known limitations: [docs/STATUS_AND_LIMITATIONS.md](docs/STATUS_AND_LIMITATIONS.md)
* Measured results: [docs/results/](docs/results/)
