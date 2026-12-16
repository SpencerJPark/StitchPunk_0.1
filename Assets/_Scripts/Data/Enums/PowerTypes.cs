public enum GeneratorKind : byte { Wood, Wind, Water }

// In the order they are kept running when there is too little electricity (CampPower_System.md CP-D10).
public enum PowerUse : byte { BodyCooler, Smelter }

public enum WireProblem : byte { None, NothingThere, SameBuilding, TooFar }
