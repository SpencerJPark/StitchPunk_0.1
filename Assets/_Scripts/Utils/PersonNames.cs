using Unity.Mathematics;

// Names are worked out from ids that are already saved, never stored (Shops_System.md SH-D7): the same person always has the same name.
public static class PersonNames
{
    private static readonly string[] FirstNames =
    {
        "Albert", "Alfred", "Ambrose", "Archibald", "Arthur", "Barnaby", "Bartholomew", "Cecil", "Clarence", "Cornelius",
        "Cuthbert", "Edgar", "Edmund", "Elias", "Ernest", "Ezra", "Frederick", "George", "Gilbert", "Harold",
        "Herbert", "Horace", "Hubert", "Isaac", "Jasper", "Josiah", "Leopold", "Mortimer", "Nathaniel", "Obadiah",
        "Percival", "Phineas", "Reginald", "Rufus", "Silas", "Solomon", "Thaddeus", "Tobias", "Walter", "Wilfred",
    };

    private static readonly string[] Surnames =
    {
        "Ashdown", "Bagshaw", "Birtwistle", "Blackwood", "Bramley", "Cartwright", "Chandler", "Crabtree", "Cribbins", "Dunmore",
        "Fairweather", "Fletcher", "Gadsby", "Garrick", "Grimshaw", "Hackett", "Hawthorne", "Hobbs", "Holloway", "Inglethorpe",
        "Kettlewell", "Lockwood", "Mudge", "Nettleship", "Oakes", "Ogden", "Pemberton", "Pickering", "Quill", "Ravenscroft",
        "Sallow", "Scoggins", "Shadwell", "Thackeray", "Tibbs", "Underhill", "Wainwright", "Whitlock", "Wicks", "Yarrow",
    };

    public static string FullName(uint personSeed, uint familySeed)
    {
        return FirstName(personSeed) + " " + Surname(familySeed);
    }

    public static string FirstName(uint personSeed)
    {
        return FirstNames[(int)(math.hash(new uint2(personSeed, 3251u)) % (uint)FirstNames.Length)];
    }

    public static string Surname(uint familySeed)
    {
        return Surnames[(int)(math.hash(new uint2(familySeed, 9341u)) % (uint)Surnames.Length)];
    }
}
