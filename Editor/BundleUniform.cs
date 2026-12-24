namespace Atelier;

// Shipped with the local editor. The ZIP supplies hash-verified XOR bytes and a
// reference diagram only. Archive names, addresses and digests are fixed here.
internal static class BundleUniform {
    internal const long PacksLength=4798213264L;
    internal static readonly ModelSet Staff=new(
        "taco-uniform-v1","Taco Bomb","Taco Bomb black uniforms","Staff · Black polos",
        "Selects the existing black polo for both employee outfits. Prints and hats stay separate. Restore any conflicting garment color edits before applying.",
        "9a8eaeb55097896858e90bc0ed6c5c7680c1ace75770461c30b554295e69c707",
        "1a005723d738fd03aaa80e05290ae78e95f159b10ef0099e997c30e2f394dfbe",760,416,
        new ModelRegion[]{
            new("Female.zlib",113127440L,15592,
                "dd7ae77ee443b8507a416f4498a7b500a7b6673024dfb1482198981d7bffc926",
                "d905194688e24d2e3d59a8fc6b9f12aa56e669f19929390c79a6eea5037d49a1"),
            new("Male.zlib",134548736L,32828,
                "14f816ed89705dcb5bf28b60a3d9dd003c67356b5a110798844d8ac7b04d99c8",
                "65d8eaa410e1e580a29742651e60409b6ba7fc16f934334ac78a1f0dc986fd33")
        });
    internal static readonly ModelSet Fountain=new(
        "taco-fountain-v1","Taco Bomb",@"Pepsi Fountain\Far tint","Fountain · Blue header",
        "Sets the distant 24/7 dispenser header to Pepsi blue (#1033C5). This model is shared across all locations using that dispenser. Close-up graphics are separate.",
        "721be0e520058a4f3af989c1c2dd18e36ef5195bb44f1f5220a5a45c9ff67fa9",
        "7730827d27da03684d4470ea9a738a42ef2a96ab012de18f911a7a6db08abacc",760,416,
        new ModelRegion[]{
            new("original.z",67793277968L,1579,
                "d27545c0594e5d9379bf449e85500cfc16ee6a2a8a164443f98a64e12f1146d1",
                "a73dff5bd44dff01d09d65fdd5ce9cad8ee7d282b799c9221ded17460f100b26")
        }){
            // The model descriptor is checked, never patched.
            Guard=(67793276944L,1016,"5e2cd38dc131cc9ba59925d7d8de2b42e5896187d992dacb557328ca5aea0d4c")
        };
}
