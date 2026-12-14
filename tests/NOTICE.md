# RealFuels test fixture attribution

`RuntimeFixture.cs` adapts the window ownership transitions from RealFuels
15.16.1 for use with managed stand-ins for native KSP objects. The original
implementation is by NathanKell and the RealFuels contributors:

- [ModuleEngineConfigs.cs](https://github.com/KSP-RO/RealFuels/blob/v15.16.1.0/Source/Engines/ModuleEngineConfigs.cs)
- [EngineConfigGUI.cs](https://github.com/KSP-RO/RealFuels/blob/v15.16.1.0/Source/Engines/UI/EngineConfigGUI.cs)
- [Upstream notice](https://github.com/KSP-RO/RealFuels/blob/v15.16.1.0/RealFuels/Readme_RF.txt)

The upstream notice states: "License remains CC-BY-SA as modified by ialdabaoth."
Those adapted portions and the modified fixture retain those upstream terms;
they are excluded from this repository's MIT license. No specific Creative
Commons version is inferred where the upstream notice does not specify one.

Changes in this fixture: native KSP/Unity objects are replaced by small managed
stand-ins; rendering is recorded rather than displayed; lifecycle helpers allow
regression tests to drive the ownership transitions without running KSP.
This test fixture is not included in the distributed plugin archive.
