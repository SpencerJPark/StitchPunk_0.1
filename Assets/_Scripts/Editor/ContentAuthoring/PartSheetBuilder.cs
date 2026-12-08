using System.Collections.Generic;
using System.IO;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Turns a posed set of quads into a PartSheetSet, its layout table, its unit-quad mesh and its material
    // (shader StitchPunk/Units/PartSheet). Re-run after moving a quad; never hand-edit the built assets.
    public static class PartSheetBuilder
    {
        public const string ShaderName = "StitchPunk/Units/PartSheet";
        public const string LayoutTableSubAssetName = "LayoutTable";

        public const string MaleHeadSourcePrefabPath = "Assets/Prefabs/Units/Visuals/MaleHead.prefab";
        public const string MaleHeadSetPath = "Assets/ScriptableObjects/Units/PartSheets/MaleHead_PartSheetSet.asset";
        public const string MaleHeadMeshPath = "Assets/Models/Units/PartSheets/MaleHead_PartSheet.asset";
        public const string MaleHeadMaterialPath = "Assets/Materials/Units/MaleHead_PartSheet.mat";
        public const string MaleHeadOriginPieceName = "HeadShape";
        public const string CitizenPrefabPath = "Assets/Prefabs/Units/MaleCitizen.prefab";
        public const string CitizenHeadPartName = "BaseHead";
        public const string CitizenEyesMeshPath = "Assets/Models/Units/MergedHead/MaleCitizenEyes.asset";
        public const string CitizenMouthMeshPath = "Assets/Models/Units/MergedHead/MaleCitizenMouth.asset";

        // The MaleHead art is drawn for a smaller unit; these fit it onto the citizen's BaseHead part (by eye).
        public const float CitizenHeadScale = 1.7f;
        public static readonly Vector2 CitizenHeadOffset = new Vector2(-0.06f, 0.15f);

        // Eyes and Mouth stay their own animated entities until slot frame tracks exist (A116); eyebrows come from the assembly.
        private static readonly string[] MaleHeadSlotPieceNames = { "HeadShape", "Hair", "Ear", "Nose", "Mustache" };

        private static readonly string[] HumanFacingNames = { "Forward", "LeftSide", "BackLeft", "Back", "BackRight", "RightSide" };

        [MenuItem("Stitch Punk/Content/Build Male Head Part Sheet")]
        public static void BuildMaleHeadFromMenu()
        {
            Debug.Log(BuildMaleHead());
        }

        public static string BuildMaleHead()
        {
            GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MaleHeadSourcePrefabPath);
            if (sourcePrefab == null)
            {
                return "Part sheet: missing " + MaleHeadSourcePrefabPath;
            }

            PartSheetSet set = LoadOrCreateSet(MaleHeadSetPath);
            set.layoutScale = CitizenHeadScale;
            set.layoutOffset = CitizenHeadOffset;

            string readProblem = ReadOneViewFromPosedPrefab(set, sourcePrefab, MaleHeadSlotPieceNames, MaleHeadOriginPieceName,
                "Front", out float[] defaultVariantBySlot, out Dictionary<string, Material> pieceMaterialByName);
            if (readProblem != null)
            {
                return "Part sheet: " + readProblem;
            }

            string buildProblem = Build(set, MaleHeadMeshPath, MaleHeadMaterialPath, defaultVariantBySlot);
            if (buildProblem != null)
            {
                return "Part sheet: " + buildProblem;
            }

            CopyLookFromPieceMaterials(set.material, pieceMaterialByName["HeadShape"], pieceMaterialByName["Hair"]);
            AssetDatabase.SaveAssetIfDirty(set.material);

            string eyesAndMouth = BuildCitizenEyesAndMouthMeshes(sourcePrefab);
            string citizen = AssignToPrefabPart(CitizenPrefabPath, CitizenHeadPartName, set);
            return "Part sheet built: " + set.slots.Length + " slots, " + set.views.Length + " view, table "
                + set.layoutTable.width + " x " + set.layoutTable.height + ". " + eyesAndMouth + ". " + citizen;
        }

        public static PartSheetSet LoadOrCreateSet(string setPath)
        {
            PartSheetSet set = AssetDatabase.LoadAssetAtPath<PartSheetSet>(setPath);
            if (set == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(setPath));
                set = ScriptableObject.CreateInstance<PartSheetSet>();
                AssetDatabase.CreateAsset(set, setPath);
            }

            return set;
        }

        // Fills sheets, slots and one view from the quads of a posed prefab. Owner fields on a slot that already
        // exists in the set are kept. A human set mirrors nothing yet: every facing points at this one view.
        public static string ReadOneViewFromPosedPrefab(PartSheetSet set, GameObject posedPrefab, string[] slotPieceNames,
            string originPieceName, string viewName, out float[] defaultVariantBySlot, out Dictionary<string, Material> pieceMaterialByName)
        {
            defaultVariantBySlot = new float[PartSheetSet.MaximumSlotCount];
            pieceMaterialByName = new Dictionary<string, Material>();

            Transform originPiece = posedPrefab.transform.Find(originPieceName);
            if (originPiece == null)
            {
                return "'" + posedPrefab.name + "' has no piece named '" + originPieceName + "' to measure from.";
            }

            Dictionary<string, PartSheetSlot> earlierSlotByName = new Dictionary<string, PartSheetSlot>();
            for (int slotIndex = 0; slotIndex < set.slots.Length; slotIndex++)
            {
                earlierSlotByName[set.slots[slotIndex].name] = set.slots[slotIndex];
            }

            List<PartSheetSheet> sheets = new List<PartSheetSheet>();
            PartSheetSlot[] slots = new PartSheetSlot[slotPieceNames.Length];
            PartSheetSlotPose[] poses = new PartSheetSlotPose[slotPieceNames.Length];

            for (int slotIndex = 0; slotIndex < slotPieceNames.Length; slotIndex++)
            {
                string pieceName = slotPieceNames[slotIndex];
                Transform piece = posedPrefab.transform.Find(pieceName);
                MeshRenderer pieceRenderer = piece != null ? piece.GetComponent<MeshRenderer>() : null;
                if (pieceRenderer == null || pieceRenderer.sharedMaterial == null)
                {
                    return "'" + posedPrefab.name + "' has no drawn quad named '" + pieceName + "'.";
                }

                Material pieceMaterial = pieceRenderer.sharedMaterial;
                pieceMaterialByName[pieceName] = pieceMaterial;
                Texture2DArray sheetTexture = pieceMaterial.GetTexture("_Texture2D_Array") as Texture2DArray;
                if (sheetTexture == null)
                {
                    return "Quad '" + pieceName + "' has no texture array on its material.";
                }

                int sheetIndex = sheets.FindIndex(sheet => sheet.texture == sheetTexture);
                if (sheetIndex < 0)
                {
                    sheetIndex = sheets.Count;
                    sheets.Add(new PartSheetSheet { texture = sheetTexture, kind = KindFromShaderName(pieceMaterial.shader.name) });
                }

                FlipbookAsset sheetLayout = FindSheetLayout(sheetTexture);
                bool slotExisted = earlierSlotByName.TryGetValue(pieceName, out PartSheetSlot slot);
                slot.name = pieceName;
                slot.sheetIndex = sheetIndex;
                slot.drawingsPerVariant = sheetLayout != null ? Mathf.Max(1, sheetLayout.drawingsPerLook) : Mathf.Max(1, slot.drawingsPerVariant);
                slot.statesPerVariant = sheetLayout != null ? Mathf.Max(1, sheetLayout.statesPerLook) : Mathf.Max(1, slot.statesPerVariant);
                if (!slotExisted)
                {
                    slot.variantCount = sheetTexture.depth / slot.LayersPerVariant;
                    slot.tintRole = GuessTintRole(pieceName);
                    slot.lit = true;
                }

                slots[slotIndex] = slot;

                int previewSlice = Mathf.RoundToInt(pieceMaterial.GetFloat("_ImageIndex"));
                defaultVariantBySlot[slotIndex] = previewSlice / slot.LayersPerVariant;

                Vector3 fromOrigin = piece.position - originPiece.position;
                Vector3 pieceScale = piece.lossyScale;
                poses[slotIndex] = new PartSheetSlotPose
                {
                    centre = new Vector2(fromOrigin.x, fromOrigin.y),
                    size = new Vector2(Mathf.Abs(pieceScale.x), Mathf.Abs(pieceScale.y)),
                    depth = fromOrigin.z,
                    flipped = pieceScale.x < 0f,
                    rotationDegrees = Mathf.DeltaAngle(originPiece.eulerAngles.z, piece.eulerAngles.z),
                    drawing = previewSlice % slot.drawingsPerVariant,
                };
            }

            set.sheets = sheets.ToArray();
            set.slots = slots;
            set.views = new[] { new PartSheetView { name = viewName, poses = poses } };
            set.facingMap = new PartSheetFacing[PartSheetSet.FacingCount];
            EditorUtility.SetDirty(set);
            return null;
        }

        // Writes the table, the mesh and the material. Returns the first problem and writes nothing when the set is not valid.
        public static string Build(PartSheetSet set, string meshPath, string materialPath, float[] defaultVariantBySlot)
        {
            string problem = set.FindFirstProblem();
            if (problem != null)
            {
                return problem;
            }

            Shader partSheetShader = Shader.Find(ShaderName);
            if (partSheetShader == null)
            {
                return "Shader '" + ShaderName + "' is missing.";
            }

            set.layoutTable = WriteLayoutTable(set);
            set.mesh = WriteUnitQuadMesh(set, meshPath);

            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(materialPath));
                material = new Material(partSheetShader);
                AssetDatabase.CreateAsset(material, materialPath);
            }

            material.shader = partSheetShader;
            material.enableInstancing = true;
            for (int sheetIndex = 0; sheetIndex < PartSheetSet.MaximumSheetCount; sheetIndex++)
            {
                material.SetTexture("_Sheet" + sheetIndex, sheetIndex < set.sheets.Length ? set.sheets[sheetIndex].texture : null);
            }

            material.SetTexture("_SlotLayoutTable", set.layoutTable);
            string[] variantGroupNames = { "_SlotVariantsA", "_SlotVariantsB", "_SlotVariantsC", "_SlotVariantsD" };
            for (int groupIndex = 0; groupIndex < variantGroupNames.Length; groupIndex++)
            {
                int firstSlot = groupIndex * 4;
                material.SetVector(variantGroupNames[groupIndex], new Vector4(
                    defaultVariantBySlot[firstSlot], defaultVariantBySlot[firstSlot + 1],
                    defaultVariantBySlot[firstSlot + 2], defaultVariantBySlot[firstSlot + 3]));
            }

            material.SetVector("_PartView", new Vector4(0f, 1f, 0f, 0f));
            EditorUtility.SetDirty(material);
            set.material = material;
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssetIfDirty(material);
            AssetDatabase.SaveAssetIfDirty(set);
            return null;
        }

        private static Texture2D WriteLayoutTable(PartSheetSet set)
        {
            int tableHeight = PartSheetLayoutTable.HeightFor(set.views.Length);
            Texture2D table = set.layoutTable;
            if (table == null || table.width != PartSheetLayoutTable.Width || table.height != tableHeight)
            {
                if (table != null)
                {
                    AssetDatabase.RemoveObjectFromAsset(table);
                    Object.DestroyImmediate(table, true);
                }

                // Float, linear, point, no mips: the shader reads exact numbers with Load.
                table = new Texture2D(PartSheetLayoutTable.Width, tableHeight, TextureFormat.RGBAFloat, false, true)
                {
                    name = LayoutTableSubAssetName,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                AssetDatabase.AddObjectToAsset(table, set);
            }

            table.SetPixels(PartSheetLayoutTable.BuildPixels(set));
            table.Apply(false, false);
            EditorUtility.SetDirty(table);
            return table;
        }

        // One unit quad a slot, slot number in UV1.x. The shader places them, so the bounds are set by hand
        // to cover every view and its mirror.
        private static Mesh WriteUnitQuadMesh(PartSheetSet set, string meshPath)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            bool meshIsNew = mesh == null;
            if (meshIsNew)
            {
                mesh = new Mesh();
            }

            FillPartMesh(mesh, set.slots);
            mesh.name = Path.GetFileNameWithoutExtension(meshPath);
            mesh.bounds = ComputePlacedBounds(set);
            if (meshIsNew)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(meshPath));
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            else
            {
                EditorUtility.SetDirty(mesh);
            }

            AssetDatabase.SaveAssetIfDirty(mesh);
            return mesh;
        }

        public static Mesh BuildPartMeshInMemory(PartSheetSlot[] slots)
        {
            Mesh mesh = new Mesh();
            FillPartMesh(mesh, slots);
            return mesh;
        }

        // One shape a slot, slot number in UV1.x: the slot's trimmed outline when it has one, else the whole unit square.
        // A vertex is a place inside the unit square, so the shader places a trimmed shape exactly as it places a square.
        private static void FillPartMesh(Mesh mesh, PartSheetSlot[] slots)
        {
            int slotCount = slots.Length;
            List<Vector3> positions = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector2> textureCoordinates = new List<Vector2>();
            List<Vector2> slotCoordinates = new List<Vector2>();
            List<int> triangleIndices = new List<int>();
            Vector2[] corners = { new Vector2(-0.5f, -0.5f), new Vector2(0.5f, -0.5f), new Vector2(-0.5f, 0.5f), new Vector2(0.5f, 0.5f) };
            int[] quadTriangles = { 0, 3, 1, 3, 0, 2 };

            for (int slotIndex = 0; slotIndex < slotCount; slotIndex++)
            {
                int firstVertexIndex = positions.Count;
                Vector2[] trimOutline = slots[slotIndex].trimOutline;
                int[] trimTriangles = slots[slotIndex].trimTriangles;
                if (trimOutline != null && trimOutline.Length >= 3 && trimTriangles != null && trimTriangles.Length >= 3)
                {
                    for (int pointIndex = 0; pointIndex < trimOutline.Length; pointIndex++)
                    {
                        positions.Add(trimOutline[pointIndex] - new Vector2(0.5f, 0.5f));
                        normals.Add(Vector3.back);
                        textureCoordinates.Add(trimOutline[pointIndex]);
                        slotCoordinates.Add(new Vector2(slotIndex, 0f));
                    }

                    for (int triangleStart = 0; triangleStart + 2 < trimTriangles.Length; triangleStart += 3)
                    {
                        Vector2 first = trimOutline[trimTriangles[triangleStart]];
                        Vector2 second = trimOutline[trimTriangles[triangleStart + 1]];
                        Vector2 third = trimOutline[trimTriangles[triangleStart + 2]];
                        // The square's triangles run clockwise seen from the front; Cull Back needs the same here.
                        bool isClockwise = (second.x - first.x) * (third.y - first.y) - (second.y - first.y) * (third.x - first.x) < 0f;
                        triangleIndices.Add(firstVertexIndex + trimTriangles[triangleStart]);
                        triangleIndices.Add(firstVertexIndex + trimTriangles[triangleStart + (isClockwise ? 1 : 2)]);
                        triangleIndices.Add(firstVertexIndex + trimTriangles[triangleStart + (isClockwise ? 2 : 1)]);
                    }

                    continue;
                }

                for (int cornerIndex = 0; cornerIndex < corners.Length; cornerIndex++)
                {
                    positions.Add(corners[cornerIndex]);
                    normals.Add(Vector3.back);
                    textureCoordinates.Add(corners[cornerIndex] + new Vector2(0.5f, 0.5f));
                    slotCoordinates.Add(new Vector2(slotIndex, 0f));
                }

                for (int triangleIndex = 0; triangleIndex < quadTriangles.Length; triangleIndex++)
                {
                    triangleIndices.Add(firstVertexIndex + quadTriangles[triangleIndex]);
                }
            }

            mesh.Clear();
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, textureCoordinates);
            mesh.SetUVs(1, slotCoordinates);
            mesh.SetTriangles(triangleIndices, 0);
        }

        private static Bounds ComputePlacedBounds(PartSheetSet set)
        {
            float furthestX = 0f;
            float lowestY = float.MaxValue;
            float highestY = float.MinValue;
            float nearestDepth = 0f;
            float furthestDepth = 0f;
            for (int viewIndex = 0; viewIndex < set.views.Length; viewIndex++)
            {
                for (int slotIndex = 0; slotIndex < set.slots.Length; slotIndex++)
                {
                    PartSheetSlotPose pose = set.views[viewIndex].poses[slotIndex];
                    Vector2 centre = pose.centre * set.layoutScale + set.layoutOffset;
                    // Half the diagonal covers the quad at any turn.
                    float reach = (pose.size * set.layoutScale).magnitude * 0.5f;
                    furthestX = Mathf.Max(furthestX, Mathf.Abs(centre.x) + reach);
                    lowestY = Mathf.Min(lowestY, centre.y - reach);
                    highestY = Mathf.Max(highestY, centre.y + reach);
                    nearestDepth = Mathf.Min(nearestDepth, pose.depth * set.layoutScale);
                    furthestDepth = Mathf.Max(furthestDepth, pose.depth * set.layoutScale);
                }
            }

            Bounds bounds = new Bounds();
            bounds.SetMinMax(new Vector3(-furthestX, lowestY, nearestDepth), new Vector3(furthestX, highestY, furthestDepth));
            return bounds;
        }

        private static void CopyLookFromPieceMaterials(Material partSheetMaterial, Material skinPieceMaterial, Material hairPieceMaterial)
        {
            partSheetMaterial.SetColor("_BaseColor", skinPieceMaterial.GetColor("_BaseColor"));
            partSheetMaterial.SetColor("_SecondaryColor", skinPieceMaterial.GetColor("_SecondaryColor"));
            partSheetMaterial.SetColor("_TertiaryColor", skinPieceMaterial.GetColor("_TertiaryColor"));
            partSheetMaterial.SetColor("_AmbientTint", skinPieceMaterial.GetColor("_AmbientTint"));
            partSheetMaterial.SetFloat("_ShadowStrength", skinPieceMaterial.GetFloat("_ShadowStrength"));
            partSheetMaterial.SetFloat("_NdotLInfluence", skinPieceMaterial.GetFloat("_NdotLInfluence"));
            partSheetMaterial.SetFloat("_PointLightBoost", skinPieceMaterial.GetFloat("_PointLightBoost"));
            partSheetMaterial.SetColor("_HairColor", hairPieceMaterial.GetColor("_BaseColor"));
            partSheetMaterial.SetFloat("_UseAltShape", hairPieceMaterial.GetFloat("_UseAltShape"));
            EditorUtility.SetDirty(partSheetMaterial);
        }

        public static string AssignToPrefabPart(string prefabPath, string partName, PartSheetSet set)
        {
            GameObject prefabContents = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                Transform part = FindDescendantByName(prefabContents.transform, partName);
                MeshFilter partMeshFilter = part != null ? part.GetComponent<MeshFilter>() : null;
                MeshRenderer partRenderer = part != null ? part.GetComponent<MeshRenderer>() : null;
                if (partMeshFilter == null || partRenderer == null)
                {
                    return "'" + prefabPath + "' has no drawn part named '" + partName + "'";
                }

                if (partMeshFilter.sharedMesh == set.mesh && partRenderer.sharedMaterial == set.material)
                {
                    return partName + " already draws the part sheet";
                }

                partMeshFilter.sharedMesh = set.mesh;
                partRenderer.sharedMaterial = set.material;
                PrefabUtility.SaveAsPrefabAsset(prefabContents, prefabPath);
                return partName + " now draws the part sheet";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabContents);
            }
        }

        // Eyes and Mouth are separate entities under BaseHead; their quads are written in each entity's own
        // frame and flattened, because the entity already carries its depth offset.
        public static string BuildCitizenEyesAndMouthMeshes(GameObject sourcePrefab)
        {
            GameObject citizenPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CitizenPrefabPath);
            Transform baseHead = citizenPrefab != null ? FindDescendantByName(citizenPrefab.transform, CitizenHeadPartName) : null;
            Transform eyes = baseHead != null ? baseHead.Find("Eyes") : null;
            Transform mouth = baseHead != null ? baseHead.Find("Mouth") : null;
            if (eyes == null || mouth == null)
            {
                return "MaleCitizen has no BaseHead/Eyes or BaseHead/Mouth, eye and mouth meshes left as they were";
            }

            int eyesVertexCount = WritePieceMesh(sourcePrefab, CitizenEyesMeshPath, eyes.localPosition, new[] { "LeftEye", "RightEye" });
            int mouthVertexCount = WritePieceMesh(sourcePrefab, CitizenMouthMeshPath, mouth.localPosition, new[] { "Mouth" });
            return "Eyes " + eyesVertexCount + " and mouth " + mouthVertexCount + " vertices";
        }

        private static int WritePieceMesh(GameObject sourcePrefab, string meshAssetPath, Vector3 ownerLocalPosition, string[] pieceNames)
        {
            List<Vector3> positions = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector2> textureCoordinates = new List<Vector2>();
            List<int> triangleIndices = new List<int>();

            Vector3 headCentre = sourcePrefab.transform.Find(MaleHeadOriginPieceName).position;
            for (int pieceIndex = 0; pieceIndex < pieceNames.Length; pieceIndex++)
            {
                Transform piece = sourcePrefab.transform.Find(pieceNames[pieceIndex]);
                Mesh pieceMesh = piece.GetComponent<MeshFilter>().sharedMesh;
                Matrix4x4 pieceToWorld = piece.localToWorldMatrix;
                int firstVertexIndex = positions.Count;
                Vector3[] piecePositions = pieceMesh.vertices;
                Vector3[] pieceNormals = pieceMesh.normals;
                Vector2[] pieceTextureCoordinates = pieceMesh.uv;
                for (int vertexIndex = 0; vertexIndex < piecePositions.Length; vertexIndex++)
                {
                    Vector3 inHeadArt = pieceToWorld.MultiplyPoint3x4(piecePositions[vertexIndex]) - headCentre;
                    Vector3 inOwner = inHeadArt * CitizenHeadScale + (Vector3)CitizenHeadOffset - ownerLocalPosition;
                    inOwner.z = 0f;
                    positions.Add(inOwner);
                    normals.Add(pieceToWorld.MultiplyVector(pieceNormals[vertexIndex]).normalized);
                    textureCoordinates.Add(pieceTextureCoordinates[vertexIndex]);
                }

                int[] pieceTriangles = pieceMesh.triangles;
                for (int triangleIndex = 0; triangleIndex < pieceTriangles.Length; triangleIndex++)
                {
                    triangleIndices.Add(firstVertexIndex + pieceTriangles[triangleIndex]);
                }
            }

            Mesh writtenMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath);
            bool meshIsNew = writtenMesh == null;
            if (meshIsNew)
            {
                writtenMesh = new Mesh();
            }

            writtenMesh.Clear();
            writtenMesh.name = Path.GetFileNameWithoutExtension(meshAssetPath);
            writtenMesh.SetVertices(positions);
            writtenMesh.SetNormals(normals);
            writtenMesh.SetUVs(0, textureCoordinates);
            writtenMesh.SetTriangles(triangleIndices, 0);
            writtenMesh.RecalculateBounds();
            if (meshIsNew)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(meshAssetPath));
                AssetDatabase.CreateAsset(writtenMesh, meshAssetPath);
            }
            else
            {
                EditorUtility.SetDirty(writtenMesh);
            }

            AssetDatabase.SaveAssetIfDirty(writtenMesh);
            return positions.Count;
        }

        // The sheet layout the owner set on the Flipbooks tab for this array, or null when none was saved.
        public static FlipbookAsset FindSheetLayout(Texture2DArray sheetTexture)
        {
            string sheetPath = AssetDatabase.GetAssetPath(sheetTexture);
            string[] flipbookGuids = AssetDatabase.FindAssets("t:FlipbookAsset");
            for (int guidIndex = 0; guidIndex < flipbookGuids.Length; guidIndex++)
            {
                FlipbookAsset flipbook = AssetDatabase.LoadAssetAtPath<FlipbookAsset>(AssetDatabase.GUIDToAssetPath(flipbookGuids[guidIndex]));
                if (flipbook != null && flipbook.texture != null && AssetDatabase.GetAssetPath(flipbook.texture) == sheetPath)
                {
                    return flipbook;
                }
            }

            return null;
        }

        // Writes the layouts read from the sheets on 2026-12-07 (spec 4.0) so the Flipbooks tab opens on them.
        // A sheet that already has a layout is left alone.
        [MenuItem("Stitch Punk/Content/Seed Male Head Sheet Layouts")]
        public static void SeedMaleHeadSheetLayoutsFromMenu()
        {
            Debug.Log(SeedMaleHeadSheetLayouts());
        }

        public static string SeedMaleHeadSheetLayouts()
        {
            int seededCount = 0;
            seededCount += SeedSheetLayout("Assets/Textures/Units/Sdf/HeadSdfArray.png", 2, 1, "Front", "Angled");
            seededCount += SeedSheetLayout("Assets/Textures/Units/Sdf/HairSdfArray.png", 4, 1, "Front", "Angled", "Side", "Back");
            seededCount += SeedSheetLayout("Assets/Textures/Units/Arrays/FacialHairArray.png", 2, 1, "Front", "Angled");
            seededCount += SeedSheetLayout("Assets/Textures/Units/Arrays/EarArray.png", 2, 1, "Front", "Behind");
            seededCount += SeedSheetLayout("Assets/Textures/Units/Arrays/EyebrowArray.png", 2, 1, "Far", "Near");
            seededCount += SeedSheetLayout("Assets/Textures/Units/Arrays/NoseArray.png", 1, 1, "Nose");
            seededCount += SeedSheetLayout("Assets/Textures/Units/Arrays/EyeArray.png", 2, 6, "Far", "Near");
            seededCount += SeedSheetLayout("Assets/Textures/Units/Arrays/MouthArray.png", 1, 64, "Mouth");
            return "Sheet layouts seeded: " + seededCount + " of 8 (the rest already had one)";
        }

        private static int SeedSheetLayout(string sheetPath, int drawingsPerLook, int statesPerLook, params string[] drawingNames)
        {
            Texture2DArray sheetTexture = AssetDatabase.LoadAssetAtPath<Texture2DArray>(sheetPath);
            FlipbookAsset flipbook = FlipbookAssetUtility.GetOrCreateFlipbookForArray(sheetTexture);
            if (flipbook == null || flipbook.HasSheetLayout)
            {
                return 0;
            }

            flipbook.drawingsPerLook = drawingsPerLook;
            flipbook.statesPerLook = statesPerLook;
            flipbook.drawingNames = new List<string>(drawingNames);
            EditorUtility.SetDirty(flipbook);
            AssetDatabase.SaveAssetIfDirty(flipbook);
            return 1;
        }

        private static PartSheetKind KindFromShaderName(string shaderName)
        {
            if (shaderName.Contains("ViewSwitchingPackedArraySdf"))
            {
                return PartSheetKind.SdfSwitch;
            }

            return shaderName.Contains("PackedArraySdf") ? PartSheetKind.SdfRecolor : PartSheetKind.Colour;
        }

        // A first guess for a new slot only; the owner sets the real role on the set.
        private static PartSheetTintRole GuessTintRole(string pieceName)
        {
            if (pieceName.Contains("Hair") || pieceName.Contains("Mustache") || pieceName.Contains("Brow"))
            {
                return PartSheetTintRole.Hair;
            }

            return pieceName.Contains("Head") || pieceName.Contains("Ear") || pieceName.Contains("Nose")
                ? PartSheetTintRole.Skin
                : PartSheetTintRole.None;
        }

        private static Transform FindDescendantByName(Transform parent, string wantedName)
        {
            Transform[] descendants = parent.GetComponentsInChildren<Transform>(true);
            for (int descendantIndex = 0; descendantIndex < descendants.Length; descendantIndex++)
            {
                if (descendants[descendantIndex].name == wantedName)
                {
                    return descendants[descendantIndex];
                }
            }

            return null;
        }
    }
}
