// Copyright (c) 2026 Spencer Park. All rights reserved.

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Sidebar host that switches between the image, recipe and array catalogs, sharing one header.</summary>
    public sealed class TexturePackerSidebar : CatalogSidebarElement
    {
        public enum SidebarMode
        {
            Images,
            Recipes,
            Arrays,
        }

        private const string ImagesModeName = "images";
        private const string RecipesModeName = "recipes";
        private const string ArraysModeName = "arrays";

        public SidebarMode ActiveMode { get; private set; }

        public ImageCatalogColumn Images { get; }

        public RecipeCatalogColumn Recipes { get; }

        public ArrayRecipeCatalogColumn Arrays { get; }

        public TexturePackerSidebar()
        {
            name = "texture-packer-sidebar";

            Images = new ImageCatalogColumn();
            Recipes = new RecipeCatalogColumn();
            Arrays = new ArrayRecipeCatalogColumn();

            AddMode(ImagesModeName, "Images", Images, Images.HeaderActions);
            AddMode(RecipesModeName, "Recipes", Recipes, Recipes.HeaderActions);
            AddMode(ArraysModeName, "Arrays", Arrays, Arrays.HeaderActions);

            // Keeps ActiveMode in sync even when a toggle click drives the mode change directly.
            ModeChanged += modeName =>
            {
                switch (modeName)
                {
                    case RecipesModeName:
                        ActiveMode = SidebarMode.Recipes;
                        break;
                    case ArraysModeName:
                        ActiveMode = SidebarMode.Arrays;
                        break;
                    default:
                        ActiveMode = SidebarMode.Images;
                        break;
                }
            };

            SetMode(SidebarMode.Images);
        }

        public void SetMode(SidebarMode mode)
        {
            switch (mode)
            {
                case SidebarMode.Recipes:
                    base.SetMode(RecipesModeName);
                    break;
                case SidebarMode.Arrays:
                    base.SetMode(ArraysModeName);
                    break;
                default:
                    base.SetMode(ImagesModeName);
                    break;
            }
        }

        public void RescanProject()
        {
            Images.RescanProject();
            Recipes.RescanProject();
            Arrays.RescanProject();
        }
    }
}
