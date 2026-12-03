using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// P5 wheat capture: BeginWheat("<label>") shoots standing wheat (strip + edge), walks a debug-stamped 5 m circle,
// then frames the flattened circle 6/30/60 s after it closes plus a second strip over it at the 30 s frame.
public static partial class GrassLookCapture
{
    enum WheatPhase { Settle, StandingStrip, EdgeSettle, WalkSettle, Walk, Wait, CircleStrip }

    const float WheatCircleRadiusMetres = 5f;
    const byte WheatCoverLayerByte = 4;
    const byte GrassCoverLayerByte = 1;
    const float WheatCircleRectangleSideMetres = 10f;
    const float TrampleRectangleLongSideMetres = 14f;
    const float TrampleRectangleShortSideMetres = 6f;
    const double WheatWalkSeconds = 6.0;
    const int WheatRingSamplePoints = 24;
    const float WheatInsideHalfSideMetres = 3f;
    const float WheatCropHalfSideMetres = WheatCircleRadiusMetres + WalkerRadiusMetres;
    const float WheatOutsideCentreOffsetMetres = 12f;
    const int WheatCropUpscale = 3;
    const int WheatFrameCount = 3;
    const double WheatRunHardSeconds = 170.0;
    const double WheatSettleCapMarginSeconds = 3.0;
    const int WheatTextLineBudget = 15;
    const int WheatSheetCellRows = 5;
    static readonly double[] WheatFrameDelaySeconds = { 6.0, 30.0, 60.0 };

    static WheatPhase wheatPhase;
    static double wheatRunDeadline;
    static double wheatNextTime;
    static double wheatSettleCap;
    static double wheatWalkStart;
    static double wheatCloseTime;
    static int wheatStripIndex;
    static int wheatFrameCursor;
    static Texture2D[] wheatStandingStrip;
    static Texture2D[] wheatCircleStrip;
    static Texture2D[] wheatFrames;
    static Texture2D[] wheatCrops;
    static Texture2D wheatEdgeFrame;
    static RectInt wheatInsideRect;
    static RectInt wheatOutsideRect;
    static RectInt wheatCircleRect;
    static List<string> wheatStatLines;
    static StringBuilder wheatReport;

    public static string BeginWheat(string label)
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("GrassLookCapture: refused, enter play mode in GrassSandbox first.");
            return "ERROR: not in play mode";
        }
        if (isRunning)
        {
            Debug.LogError("GrassLookCapture: refused, a capture is already running.");
            return "ERROR: already running";
        }
        zoomController = UnityEngine.Object.FindFirstObjectByType<CameraZoomController>();
        gameCamera = Camera.main != null ? Camera.main : UnityEngine.Object.FindFirstObjectByType<Camera>();
        if (zoomController == null || gameCamera == null)
        {
            Debug.LogError("GrassLookCapture: refused, no CameraZoomController or Camera in the loaded scenes.");
            return "ERROR: no follow camera";
        }

        roundLabel = label;
        outputFolder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "GrassWeather"));
        Directory.CreateDirectory(outputFolder);
        string sheetPath = Path.Combine(outputFolder, "P5_" + label + "_sheet.png");
        wheatReport = new StringBuilder();

        trampleRenderer = UnityEngine.Object.FindFirstObjectByType<GrassTrampleFieldRenderer>();
        if (trampleRenderer == null)
        {
            string message = "FAILED: no GrassTrampleFieldRenderer in the loaded scenes";
            Debug.LogError("GrassLookCapture: " + message);
            File.WriteAllText(Path.Combine(outputFolder, "P5_" + label + "_done.txt"), message + "\n");
            return "ERROR: no GrassTrampleFieldRenderer";
        }
        carpetRenderer = UnityEngine.Object.FindFirstObjectByType<GrassCarpetRenderer>();

        wheatStandingStrip = new Texture2D[StripFrameCount];
        wheatCircleStrip = new Texture2D[StripFrameCount];
        wheatFrames = new Texture2D[WheatFrameCount];
        wheatCrops = new Texture2D[WheatFrameCount];
        wheatEdgeFrame = null;
        wheatStatLines = new List<string>();
        WheatFieldCentre = WheatFieldDefaultCentre;
        Vector3 chosenWheatCircleCentre;
        bool wheatCircleFound = TryFindUniformCoverRectangle(WheatCoverLayerByte, WheatCircleRectangleSideMetres, WheatCircleRectangleSideMetres, WheatFieldDefaultCentre, out chosenWheatCircleCentre);
        if (wheatCircleFound) WheatFieldCentre = chosenWheatCircleCentre;
        wheatStatLines.Add(DescribeCoverRectangleSearch("wheat circle", WheatCoverLayerByte, WheatCircleRectangleSideMetres, WheatCircleRectangleSideMetres, wheatCircleFound, chosenWheatCircleCentre));
        wheatStripIndex = 0;
        wheatFrameCursor = 0;

        savedPosition = gameCamera.transform.position;
        savedRotation = gameCamera.transform.rotation;
        savedFieldOfView = gameCamera.fieldOfView;
        savedOrthographic = gameCamera.orthographic;
        savedOrthographicSize = gameCamera.orthographicSize;
        savedTargetTexture = gameCamera.targetTexture;
        savedZoomCurrentOffset = ZoomCurrentOffsetField != null ? (float)ZoomCurrentOffsetField.GetValue(zoomController) : DefaultZoomOffset;
        disabledBrains = new List<Behaviour>();
        framesCaptured = 0;
        doneReport = new StringBuilder();
        captureTexture = new RenderTexture(RenderWidth, RenderHeight, 24, RenderTextureFormat.ARGB32);

        // PoseCameraForSandboxView reads these two for its yaw and look target.
        defaultViewForward = Vector3.forward;
        zoomLookTarget = WheatFieldCentre;
        zoomController.SetOffsetInstant(DefaultZoomOffset);
        PoseWheatCameraOnFieldCentre();
        ResetRingSettleTracking();

        double now = EditorApplication.timeSinceStartup;
        wheatRunDeadline = now + WheatRunHardSeconds;
        wheatNextTime = now + TrampleSettleSeconds;
        wheatSettleCap = now + TrampleSettleSeconds + RingSettleCapSeconds + WheatSettleCapMarginSeconds;
        wheatPhase = WheatPhase.Settle;
        isRunning = true;
        EditorApplication.update += OnWheatUpdate;
        EditorApplication.playModeStateChanged += OnWheatPlayModeStateChanged;
        return sheetPath;
    }

    const float CoverRectangleSearchRadiusMetres = 60f;
    const float CoverRectangleCandidateStepMetres = 1f;

    static Dictionary<Vector2Int, TerrainTileData> BuildCoverTilesByCoordinate()
    {
        Dictionary<Vector2Int, TerrainTileData> tilesByCoordinate = new Dictionary<Vector2Int, TerrainTileData>();
        if (carpetRenderer == null || carpetRenderer.coverTileData == null) return tilesByCoordinate;
        foreach (TerrainTileData tileData in carpetRenderer.coverTileData)
        {
            if (tileData != null) tilesByCoordinate[tileData.coordinate] = tileData;
        }
        return tilesByCoordinate;
    }

    // Finds the centre nearest the target of a sizeX by sizeZ axis-aligned rectangle whose every 0.5 m cover cell holds the layer byte.
    // A summed-area table of matching cells makes each candidate an O(1) check.
    static bool TryFindUniformCoverRectangle(byte layerByte, float sizeXMetres, float sizeZMetres, Vector3 target, out Vector3 centre)
    {
        centre = target;
        Dictionary<Vector2Int, TerrainTileData> tilesByCoordinate = BuildCoverTilesByCoordinate();
        if (tilesByCoordinate.Count == 0) return false;

        float originX = Mathf.Floor(target.x - CoverRectangleSearchRadiusMetres);
        float originZ = Mathf.Floor(target.z - CoverRectangleSearchRadiusMetres);
        int cellsPerSide = Mathf.CeilToInt(CoverRectangleSearchRadiusMetres * 2f / CoverCellMetres) + 2;
        int tableStride = cellsPerSide + 1;
        int[] matchingCellsBefore = new int[tableStride * tableStride];
        for (int row = 0; row < cellsPerSide; row++)
        {
            float cellCentreZ = originZ + (row + 0.5f) * CoverCellMetres;
            for (int column = 0; column < cellsPerSide; column++)
            {
                float cellCentreX = originX + (column + 0.5f) * CoverCellMetres;
                int matches = LookUpCoverLayerByte(tilesByCoordinate, cellCentreX, cellCentreZ) == layerByte ? 1 : 0;
                matchingCellsBefore[(row + 1) * tableStride + column + 1] = matches
                    + matchingCellsBefore[row * tableStride + column + 1]
                    + matchingCellsBefore[(row + 1) * tableStride + column]
                    - matchingCellsBefore[row * tableStride + column];
            }
        }

        int rectangleCellsX = Mathf.RoundToInt(sizeXMetres / CoverCellMetres);
        int rectangleCellsZ = Mathf.RoundToInt(sizeZMetres / CoverCellMetres);
        int candidatesPerSide = Mathf.FloorToInt(CoverRectangleSearchRadiusMetres * 2f / CoverRectangleCandidateStepMetres);
        float bestDistanceSquared = float.MaxValue;
        bool found = false;
        for (int candidateRow = 0; candidateRow <= candidatesPerSide; candidateRow++)
        {
            float candidateZ = originZ + candidateRow * CoverRectangleCandidateStepMetres;
            int firstRow = Mathf.RoundToInt((candidateZ - sizeZMetres * 0.5f - originZ) / CoverCellMetres);
            if (firstRow < 0 || firstRow + rectangleCellsZ > cellsPerSide) continue;
            for (int candidateColumn = 0; candidateColumn <= candidatesPerSide; candidateColumn++)
            {
                float candidateX = originX + candidateColumn * CoverRectangleCandidateStepMetres;
                int firstColumn = Mathf.RoundToInt((candidateX - sizeXMetres * 0.5f - originX) / CoverCellMetres);
                if (firstColumn < 0 || firstColumn + rectangleCellsX > cellsPerSide) continue;
                float deltaX = candidateX - target.x;
                float deltaZ = candidateZ - target.z;
                float distanceSquared = deltaX * deltaX + deltaZ * deltaZ;
                if (distanceSquared >= bestDistanceSquared) continue;
                int matchingCells = matchingCellsBefore[(firstRow + rectangleCellsZ) * tableStride + firstColumn + rectangleCellsX]
                    - matchingCellsBefore[firstRow * tableStride + firstColumn + rectangleCellsX]
                    - matchingCellsBefore[(firstRow + rectangleCellsZ) * tableStride + firstColumn]
                    + matchingCellsBefore[firstRow * tableStride + firstColumn];
                if (matchingCells != rectangleCellsX * rectangleCellsZ) continue;
                bestDistanceSquared = distanceSquared;
                centre = new Vector3(candidateX, 0f, candidateZ);
                found = true;
            }
        }
        return found;
    }

    static string DescribeCoverRectangleSearch(string name, byte layerByte, float sizeXMetres, float sizeZMetres, bool found, Vector3 centre)
    {
        string size = sizeXMetres.ToString("F0") + "x" + sizeZMetres.ToString("F0");
        if (!found) return "RECT " + name + " layer " + layerByte + " size " + size + ": NONE FOUND, fell back to the fixed aim";
        return "RECT " + name + " layer " + layerByte + " size " + size + " centre x=" + centre.x.ToString("F1") + " z=" + centre.z.ToString("F1");
    }

    static void PoseWheatCameraOnFieldCentre()
    {
        Quaternion rotation = Quaternion.Euler(PosePitchDegrees, 0f, 0f);
        DisableCinemachineBrains();
        gameCamera.transform.rotation = rotation;
        gameCamera.transform.position = WheatFieldCentre - rotation * Vector3.forward * PoseDistanceMetres;
        gameCamera.fieldOfView = PoseFieldOfView;
    }

    static void OnWheatPlayModeStateChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode) AbortWheat("play mode exited mid-run");
    }

    static void OnWheatUpdate()
    {
        if (!isRunning) return;
        if (!Application.isPlaying || gameCamera == null || trampleRenderer == null)
        {
            AbortWheat("play mode, camera or trample renderer went away");
            return;
        }
        double now = EditorApplication.timeSinceStartup;
        if (now > wheatRunDeadline)
        {
            wheatReport.AppendLine("TIMEOUT whole run in phase " + wheatPhase);
            FinishWheat("whole run timed out");
            return;
        }

        try
        {
            switch (wheatPhase)
            {
                case WheatPhase.Settle:
                    if (now < wheatNextTime) return;
                    if (now < wheatSettleCap && !HasRingSettledOrCapHit()) return;
                    wheatPhase = WheatPhase.StandingStrip;
                    wheatStripIndex = 0;
                    wheatNextTime = now;
                    return;

                case WheatPhase.StandingStrip:
                    if (now < wheatNextTime) return;
                    wheatStandingStrip[wheatStripIndex] = RenderFrame();
                    framesCaptured++;
                    WritePng(wheatStandingStrip[wheatStripIndex], "P5_" + roundLabel + "_standing_strip" + wheatStripIndex + ".png");
                    wheatStripIndex++;
                    wheatNextTime = now + StripIntervalSeconds;
                    if (wheatStripIndex >= StripFrameCount)
                    {
                        PoseCameraForSandboxView(ViewKind.WheatEdge);
                        wheatPhase = WheatPhase.EdgeSettle;
                        wheatNextTime = now + SettleSeconds;
                    }
                    return;

                case WheatPhase.EdgeSettle:
                    if (now < wheatNextTime) return;
                    wheatEdgeFrame = RenderFrame();
                    framesCaptured++;
                    WritePng(wheatEdgeFrame, "P5_" + roundLabel + "_wheatedge.png");
                    PoseWheatCameraOnFieldCentre();
                    ResetRingSettleTracking();
                    wheatPhase = WheatPhase.WalkSettle;
                    wheatNextTime = now + SettleSeconds;
                    wheatSettleCap = now + SettleSeconds + RingSettleCapSeconds + WheatSettleCapMarginSeconds;
                    return;

                case WheatPhase.WalkSettle:
                    if (now < wheatNextTime) return;
                    if (now < wheatSettleCap && !HasRingSettledOrCapHit()) return;
                    ComputeWheatRects();
                    wheatWalkStart = now;
                    wheatPhase = WheatPhase.Walk;
                    return;

                case WheatPhase.Walk:
                    StampWheatWalkerAt(Math.Min(now - wheatWalkStart, WheatWalkSeconds));
                    if (now - wheatWalkStart >= WheatWalkSeconds)
                    {
                        wheatCloseTime = now;
                        wheatFrameCursor = 0;
                        wheatPhase = WheatPhase.Wait;
                    }
                    return;

                case WheatPhase.Wait:
                    if (wheatFrameCursor >= WheatFrameCount)
                    {
                        FinishWheat(null);
                        return;
                    }
                    if (now < wheatCloseTime + WheatFrameDelaySeconds[wheatFrameCursor]) return;
                    CaptureWheatFrame(wheatFrameCursor, now - wheatCloseTime);
                    wheatFrameCursor++;
                    if (wheatFrameCursor == 2)
                    {
                        wheatStripIndex = 0;
                        wheatNextTime = now;
                        wheatPhase = WheatPhase.CircleStrip;
                    }
                    return;

                case WheatPhase.CircleStrip:
                    if (now < wheatNextTime) return;
                    wheatCircleStrip[wheatStripIndex] = RenderFrame();
                    framesCaptured++;
                    WritePng(wheatCircleStrip[wheatStripIndex], "P5_" + roundLabel + "_circle_strip" + wheatStripIndex + ".png");
                    wheatStripIndex++;
                    wheatNextTime = now + StripIntervalSeconds;
                    if (wheatStripIndex >= StripFrameCount) wheatPhase = WheatPhase.Wait;
                    return;
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            wheatReport.AppendLine("EXCEPTION in phase " + wheatPhase + ": " + exception);
            FinishWheat("exception: " + exception.Message);
        }
    }

    static void StampWheatWalkerAt(double elapsedSeconds)
    {
        float angleRadians = (float)(elapsedSeconds / WheatWalkSeconds) * Mathf.PI * 2f;
        Vector3 walkerPosition = WheatFieldCentre + new Vector3(Mathf.Cos(angleRadians), 0f, Mathf.Sin(angleRadians)) * WheatCircleRadiusMetres;
        Vector2 tangentXZ = new Vector2(-Mathf.Sin(angleRadians), Mathf.Cos(angleRadians));
        trampleRenderer.DebugStamp(walkerPosition, tangentXZ, WalkerRadiusMetres);
    }

    static RectInt WheatProjectGroundSquare(Vector3 centre, float halfSideMetres)
    {
        gameCamera.aspect = RenderWidth / (float)RenderHeight;
        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
        {
            float signX = (cornerIndex & 1) == 0 ? -1f : 1f;
            float signZ = (cornerIndex & 2) == 0 ? -1f : 1f;
            Vector3 viewport = gameCamera.WorldToViewportPoint(centre + new Vector3(signX * halfSideMetres, 0f, signZ * halfSideMetres));
            minX = Mathf.Min(minX, viewport.x * RenderWidth);
            maxX = Mathf.Max(maxX, viewport.x * RenderWidth);
            minY = Mathf.Min(minY, viewport.y * RenderHeight);
            maxY = Mathf.Max(maxY, viewport.y * RenderHeight);
        }
        gameCamera.ResetAspect();
        int left = Mathf.Clamp(Mathf.FloorToInt(minX), 0, RenderWidth - 8);
        int bottom = Mathf.Clamp(Mathf.FloorToInt(minY), 0, RenderHeight - 8);
        int width = Mathf.Clamp(Mathf.CeilToInt(maxX) - left, 8, RenderWidth - left);
        int height = Mathf.Clamp(Mathf.CeilToInt(maxY) - bottom, 8, RenderHeight - bottom);
        return new RectInt(left, bottom, width, height);
    }

    static void ComputeWheatRects()
    {
        wheatInsideRect = WheatProjectGroundSquare(WheatFieldCentre, WheatInsideHalfSideMetres);
        wheatOutsideRect = WheatProjectGroundSquare(WheatFieldCentre + new Vector3(WheatOutsideCentreOffsetMetres, 0f, 0f), WheatInsideHalfSideMetres);
        wheatCircleRect = WheatProjectGroundSquare(WheatFieldCentre, WheatCropHalfSideMetres);
        wheatStatLines.Add("CAM POS " + FormatTramplePoint(gameCamera.transform.position) + " FWD " + FormatTramplePoint(gameCamera.transform.forward));
        wheatStatLines.Add("RECT INSIDE " + RectText(wheatInsideRect) + " OUTSIDE " + RectText(wheatOutsideRect) + " CIRCLE " + RectText(wheatCircleRect));
    }

    static string RectText(RectInt rect)
    {
        return rect.x + "," + rect.y + "," + rect.width + "," + rect.height;
    }

    static void CaptureWheatFrame(int frameIndex, double elapsedSinceClose)
    {
        Texture2D frame = RenderFrame();
        wheatFrames[frameIndex] = frame;
        framesCaptured++;
        string delayText = WheatFrameDelaySeconds[frameIndex].ToString("F0");
        WritePng(frame, "P5_" + roundLabel + "_wheat_" + delayText + "s.png");

        Color32[] cropRegion = ExtractRegion(frame.GetPixels32(), wheatCircleRect);
        Texture2D cropTexture = new Texture2D(wheatCircleRect.width * WheatCropUpscale, wheatCircleRect.height * WheatCropUpscale, TextureFormat.RGB24, false);
        Color32[] upscaled = new Color32[cropTexture.width * cropTexture.height];
        for (int rowIndex = 0; rowIndex < cropTexture.height; rowIndex++)
        {
            for (int columnIndex = 0; columnIndex < cropTexture.width; columnIndex++)
            {
                upscaled[rowIndex * cropTexture.width + columnIndex] =
                    cropRegion[(rowIndex / WheatCropUpscale) * wheatCircleRect.width + columnIndex / WheatCropUpscale];
            }
        }
        cropTexture.SetPixels32(upscaled);
        cropTexture.Apply();
        wheatCrops[frameIndex] = cropTexture;
        WritePng(cropTexture, "P5_" + roundLabel + "_wheat_crop_" + delayText + "s.png");

        float slowSum = 0f;
        for (int pointIndex = 0; pointIndex < WheatRingSamplePoints; pointIndex++)
        {
            float angleRadians = pointIndex / (float)WheatRingSamplePoints * Mathf.PI * 2f;
            Vector2 ringPoint = new Vector2(WheatFieldCentre.x + Mathf.Cos(angleRadians) * WheatCircleRadiusMetres,
                WheatFieldCentre.z + Mathf.Sin(angleRadians) * WheatCircleRadiusMetres);
            slowSum += trampleRenderer.SampleFieldAtWorld(ringPoint).w;
        }
        Vector2 untouchedPoint = new Vector2(WheatFieldCentre.x + WheatOutsideCentreOffsetMetres, WheatFieldCentre.z);
        wheatStatLines.Add("SLOW A MEAN ON RING T " + delayText + " S (REAL " + elapsedSinceClose.ToString("F2") + "): "
            + (slowSum / WheatRingSamplePoints).ToString("F3") + " UNTOUCHED POINT " + trampleRenderer.SampleFieldAtWorld(untouchedPoint).w.ToString("F3"));
    }

    static string WheatMotionLine(string name, Texture2D[] frames, RectInt rect)
    {
        StringBuilder line = new StringBuilder("MOTION " + name + " (MEAN ABS DIFF 0-255):");
        double total = 0.0;
        int pairCount = 0;
        for (int frameIndex = 1; frameIndex < frames.Length; frameIndex++)
        {
            if (frames[frameIndex - 1] == null || frames[frameIndex] == null) continue;
            Color32[] previousRegion = ExtractRegion(frames[frameIndex - 1].GetPixels32(), rect);
            Color32[] currentRegion = ExtractRegion(frames[frameIndex].GetPixels32(), rect);
            double difference = 0.0;
            for (int pixelIndex = 0; pixelIndex < currentRegion.Length; pixelIndex++)
            {
                difference += Math.Abs(currentRegion[pixelIndex].r - previousRegion[pixelIndex].r)
                    + Math.Abs(currentRegion[pixelIndex].g - previousRegion[pixelIndex].g)
                    + Math.Abs(currentRegion[pixelIndex].b - previousRegion[pixelIndex].b);
            }
            double pairMean = difference / (currentRegion.Length * 3.0);
            line.Append(" ").Append(pairMean.ToString("F4"));
            total += pairMean;
            pairCount++;
        }
        line.Append(" MEAN ").Append(pairCount > 0 ? (total / pairCount).ToString("F4") : "NONE");
        return line.ToString();
    }

    static void BuildWheatSheet(string sheetPath, List<string> statLines)
    {
        int sheetWidth = SheetCellWidth * SheetColumns;
        int sheetHeight = SheetCellHeight * (WheatSheetCellRows + 1);
        Color32[] sheetPixels = new Color32[sheetWidth * sheetHeight];
        Color32 backgroundColour = new Color32(24, 24, 28, 255);
        for (int pixelIndex = 0; pixelIndex < sheetPixels.Length; pixelIndex++) sheetPixels[pixelIndex] = backgroundColour;

        List<Texture2D> cellTextures = new List<Texture2D>();
        List<string> cellCaptions = new List<string>();
        for (int stripIndex = 0; stripIndex < StripFrameCount; stripIndex++)
        {
            cellTextures.Add(wheatStandingStrip[stripIndex]);
            cellCaptions.Add("STANDING STRIP " + stripIndex);
        }
        cellTextures.Add(wheatEdgeFrame);
        cellCaptions.Add("WHEAT EDGE");
        for (int frameIndex = 0; frameIndex < WheatFrameCount; frameIndex++)
        {
            cellTextures.Add(wheatFrames[frameIndex]);
            cellCaptions.Add("CIRCLE T " + WheatFrameDelaySeconds[frameIndex].ToString("F0") + " S");
        }
        for (int frameIndex = 0; frameIndex < WheatFrameCount; frameIndex++)
        {
            cellTextures.Add(wheatCrops[frameIndex]);
            cellCaptions.Add("CROP 3X T " + WheatFrameDelaySeconds[frameIndex].ToString("F0") + " S");
        }
        cellTextures.Add(wheatCircleStrip[0]);
        cellCaptions.Add("CIRCLE STRIP 0 AT 30 S");
        cellTextures.Add(wheatCircleStrip[StripFrameCount - 1]);
        cellCaptions.Add("CIRCLE STRIP " + (StripFrameCount - 1) + " AT 30 S");

        for (int cellIndex = 0; cellIndex < cellTextures.Count && cellIndex < SheetColumns * WheatSheetCellRows; cellIndex++)
        {
            if (cellTextures[cellIndex] == null) continue;
            DrawCell(sheetPixels, sheetWidth, cellIndex % SheetColumns, cellIndex / SheetColumns, cellTextures[cellIndex], ToSheetSafeText(cellCaptions[cellIndex]));
        }
        int firstLineBottom = sheetHeight - WheatSheetCellRows * SheetCellHeight - 24;
        for (int lineIndex = 0; lineIndex < statLines.Count && lineIndex < WheatTextLineBudget; lineIndex++)
        {
            DrawLabel(sheetPixels, sheetWidth, 6, firstLineBottom - lineIndex * 22, ToSheetSafeText(statLines[lineIndex]));
        }

        Texture2D sheet = new Texture2D(sheetWidth, sheetHeight, TextureFormat.RGB24, false);
        sheet.SetPixels32(sheetPixels);
        sheet.Apply();
        File.WriteAllBytes(sheetPath, sheet.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(sheet);
    }

    // The done file is written last so a poller that sees it can trust the sheet and stats file already exist.
    static void FinishWheat(string endNote)
    {
        string sheetPath = Path.Combine(outputFolder, "P5_" + roundLabel + "_sheet.png");
        try
        {
            List<string> statLines = new List<string>(wheatStatLines);
            statLines.Add("EXPECTATION: FLATTENED CARDS STAND STILL SO INSIDE MOTION SHOULD BE NEAR 0; OUTSIDE SHOWS NORMAL WIND SWAY.");
            if (wheatInsideRect.width > 0)
            {
                statLines.Add(WheatMotionLine("STANDING INSIDE", wheatStandingStrip, wheatInsideRect));
                statLines.Add(WheatMotionLine("STANDING OUTSIDE", wheatStandingStrip, wheatOutsideRect));
                statLines.Add(WheatMotionLine("CIRCLE 30 S INSIDE (EXPECT NEAR 0)", wheatCircleStrip, wheatInsideRect));
                statLines.Add(WheatMotionLine("CIRCLE 30 S OUTSIDE", wheatCircleStrip, wheatOutsideRect));
            }
            BuildWheatSheet(sheetPath, statLines);
            File.WriteAllText(Path.Combine(outputFolder, "P5_" + roundLabel + "_stats.txt"), string.Join("\n", statLines) + "\n");
            StringBuilder doneText = new StringBuilder();
            if (endNote != null) doneText.AppendLine("ENDED EARLY: " + endNote);
            doneText.AppendLine("frames captured: " + framesCaptured);
            doneText.AppendLine("sheet: " + sheetPath);
            doneText.Append(wheatReport);
            foreach (string statLine in statLines) doneText.AppendLine(statLine);
            File.WriteAllText(Path.Combine(outputFolder, "P5_" + roundLabel + "_done.txt"), doneText.ToString());
            Debug.Log("GrassLookCapture: wheat done, " + sheetPath);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            AbortWheat("exception while building sheet: " + exception.Message);
            return;
        }
        WheatCleanup();
    }

    static void AbortWheat(string reason)
    {
        Debug.LogWarning("GrassLookCapture: wheat aborted, " + reason);
        try
        {
            if (outputFolder != null && wheatReport != null)
            {
                File.WriteAllText(Path.Combine(outputFolder, "P5_" + roundLabel + "_done.txt"),
                    "ABORTED: " + reason + "\nframes captured: " + framesCaptured + "\n" + wheatReport);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        WheatCleanup();
    }

    static void WheatCleanup()
    {
        EditorApplication.update -= OnWheatUpdate;
        EditorApplication.playModeStateChanged -= OnWheatPlayModeStateChanged;
        DestroyAll(wheatStandingStrip);
        DestroyAll(wheatCircleStrip);
        DestroyAll(wheatFrames);
        DestroyAll(wheatCrops);
        if (wheatEdgeFrame != null) UnityEngine.Object.DestroyImmediate(wheatEdgeFrame);
        wheatStandingStrip = null;
        wheatCircleStrip = null;
        wheatFrames = null;
        wheatCrops = null;
        wheatEdgeFrame = null;
        trampleRenderer = null;
        Cleanup();
    }
}
