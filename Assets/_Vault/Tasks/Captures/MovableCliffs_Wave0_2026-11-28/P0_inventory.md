# P0 inventory: readers and writers of what MC-D10 removes (2026-11-28, Haiku verifier, grep only)
Base path `Assets/_Scripts/`. W/R is a regex hint, check each W before deleting. Packages/ had no hits.

| Group | Symbol | Files (lines) |
|---|---|---|
| 1 | baseTerraceLevels | Data/Terrain/TerrainTileData 45; Editor/Terrain/Terraces/TerraceLevelField 27; TerracePlateauPlanSheet 118,121,234; TerracePlateauRaster 238; TerraceTileAssembly 50; Editor/Terrain/TerrainGenerateTool 86,96; TerrainTestWorldContent 192. Tests: TerraceLevelFieldTests, TerraceTileMeshBuilderTests, TerrainProceduralGeneratorTests |
| 2 | handTerraceLevels | TerrainTileData 46,74-77; Brushes/TerrainTerraceBrush 302-311; TerraceLevelField 21; TerraceTileAssembly 50; TerrainGenerateTool 81; TerrainTestWorldContent 203,222. Tests: TerraceLevelFieldTests |
| 3 | step kinds (base/hand/Effective/Ensure/IsHillStep/NoHand) | TerrainTileData 31-130; TerracePlateauMetrics 66,118,127,128; TerracePlateauPlanSheet 123,235,264; TerracePlateauRaster 261; TerraceTileAssembly 118,431; TerraceTileMeshBuilder 171,728; TerrainGenerateTool 97,137,138; TerrainProceduralGenerator 556. Tests: TerrainProceduralGeneratorTests |
| 4 | rollIndex | TerrainTileData 50; TerracePlateauPlanSheet (19 hits); TerracePlateauRaster (11); TerrainGenerateTool 95,165,171,210; TerrainProceduralGenerator (29); Window/TerrainGeneratePanel 431-497 (reroll UI); Utils/Terrain/TerracePlateauField (7). Tests: TerracePlateauFieldTests, TerrainProceduralGeneratorTests |
| 5 | TerrainTerraceBrush | Brushes/TerrainTerraceBrush; Window/TerrainTerracesPanel. No tests |
| 6 | TerraceRamp, TerraceRampMeshBuilder | MonoBehaviours/Terrain/TerraceRamp; TerrainTerraceBrush 473,474; Nav/TerrainNavBaker 272; Terraces/TerraceRampMeshBuilder; TerraceTileAssembly (12); TerraceTileMeshBuilder 37,161,211-223; TerrainGenerateTool (8); TerrainProceduralGenerator (11); TerrainTestWorldContent 195,250,251; TerrainTileBuilder 13. Tests: TerraceRampMeshBuilderTests, TerrainProceduralGeneratorTests, TerrainRebakeGateTests |
| 7 | noise field + raster | Data/Terrain/TerracePlateauStyle 23; TerrainGenerationProfile 145; TerrainWorldProfile 34; TerrainNavBaker 232; Strategic/TerrainStrategicBuilder 178; Terraces/TerraceEdgeTileOutline 15; TerraceLevelField; TerracePlateauMetrics; TerracePlateauPlanSheet; TerracePlateauRaster; TerraceTileAssembly; TerraceTileMeshBuilder 29-47,730; TerrainGenerateTool; TerrainProceduralGenerator; TerrainTestWorldContent; TerrainGeneratePanel 431; Utils/Terrain/TerracePlateauField. Tests: TerraceLevelFieldTests, TerracePlateauFieldTests, TerraceTileMeshBuilderTests, TerrainProceduralGeneratorTests |
| 8 | lip/foot ribbons | Terraces/TerraceDressingBuilder; TerraceRampMeshBuilder 462-508; TerraceTileAssembly 324; TerraceTileMeshBuilder 16,537,873,956-1033. No tests |
| 9 | KEPT seam: TerrainTerraceEvents, TerrainTerraceBaker | TerrainTerraceBrush 430; Terraces/TerrainTerraceBaker; TerraceRamp 93; MonoBehaviours/Terrain/TerrainTerraceEvents |

Files touching 3+ groups (wave 2 split these first): TerrainTileData (263 lines), TerraceLevelField (400), TerracePlateauPlanSheet (461),
TerracePlateauRaster (919), TerraceTileAssembly (599), TerraceTileMeshBuilder (1098), TerrainGenerateTool (231),
TerrainProceduralGenerator (883), TerrainTestWorldContent (527), TerrainTerraceBrush (531), TerrainProceduralGeneratorTests (595), TerraceLevelFieldTests (141).
