# REC-PE6C3B — Opt-in player and AI turn coordination

Baseline PR #1379, CI accepted. One trusted provincial expansion request per turn, scoped to a human or AI owner, is threaded through the UI-neutral player session, demographic interaction host and existing AI turn boundary. No change to the standard start profile.

In the territorial profile the existing H7 growth estimator is unsupported. When the explicit expansion slot is active, defer these AI reviews instead of performing a competing planning pass. Verified human growth drafts are converted using the native budget order; all explicit orders have priority. Exactly one native publication is returned. The host retains its opening-bound commitment only after a successful close; Manual permission pauses a funded commitment, and changing its scope is rejected. The legacy continuation archive explicitly refuses this opt-in mode until its receipts can be restored faithfully.

Tests cover native hash parity, AI deferral, the real player boundary, manual priority, exact close counts and explicit save guard. Funded profitability selection, persistence and default activation remain separate gates. No multi-province automatic scheduler is introduced.

CI: SuefProvincialEconomicExpansionTests, SuefColonizationCombinedTests, SuefAlignedAiGrowthTests, SuefExperimentalStartConfigurationTests. Godot/depth/statehash skip: no viewer or canonical format change.
