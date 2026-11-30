using System.Collections.Generic;

namespace AmberIndex.Tests.Support;

/// <summary>
/// The recorded upstream identity of every vendored third-party fixture: its name under <c>Fixtures/</c>, its
/// length and its git blob id at the pinned upstream commit. Generated from <c>git ls-tree -r -l</c> of the upstream
/// repository (never from the copied files), so the tests compare the embedded bytes against what upstream committed.
/// Each set's <c>README.md</c> records the source, commit, licence and the re-vendoring steps that regenerate this table.
/// </summary>
internal static class VendoredFixtures
{
    /// <summary>The DTCG community-group test suite folder: <c>test-suite/</c> at <c>882ebd6716abef9a46d8ef5fb12e82009d6cee2e</c>.</summary>
    public const string DtcgTestSuiteFolder = "dtcg-test-suite/";

    /// <summary>The Terrazzo real-world files folder: <c>terrazzoapp/terrazzo</c> at <c>f4418d2818c3f89f791dc8bd3e7eafe6e77dd6c2</c>.</summary>
    public const string TerrazzoFolder = "terrazzo/";

    /// <summary>
    /// Every vendored set's folder. Fixtures under these folders are checked against the blob ids recorded here and
    /// are kept out of <c>Fixtures/fixtures.sha256</c>; <c>eng/Update-FixtureManifest.ps1</c> holds the same list.
    /// </summary>
    public static IReadOnlyList<string> Folders { get; } = [DtcgTestSuiteFolder, TerrazzoFolder];

    /// <summary>Returns whether a fixture name lies in a vendored set's folder.</summary>
    /// <param name="name">The fixture's path relative to <c>Fixtures/</c>, with <c>/</c> separators.</param>
    public static bool IsVendored(string name)
    {
        foreach (var folder in Folders)
        {
            if (name.StartsWith(folder, System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The Format Module 2025.10 fixtures and their manifest, upstream <c>test-suite/tests/2025.10/format/</c>.</summary>
    public static IReadOnlyList<VendoredFile> DtcgTestSuite { get; } =
    [
        new("dtcg-test-suite/tests/2025.10/format/manifest.json", 75047, "0f21d6e442494af6c603e21e255274a4e8444eae"),
        new("dtcg-test-suite/tests/2025.10/format/negative/borders/border-composite-color-wrong-type.json", 362, "df9688d4bc004273469f937adbeaad60bd95a923"),
        new("dtcg-test-suite/tests/2025.10/format/negative/borders/border-missing-color.json", 308, "87e0466ddd91b3141b1604ded88b1449d8586815"),
        new("dtcg-test-suite/tests/2025.10/format/negative/borders/border-missing-style.json", 372, "3bf1a09ce3bebf2e801c94b6f07888d076a49ae3"),
        new("dtcg-test-suite/tests/2025.10/format/negative/borders/border-missing-width.json", 329, "50e7c77ef1b000a8fc8fbe82fe5d70ca5c01bed6"),
        new("dtcg-test-suite/tests/2025.10/format/negative/borders/border-style-wrong-type.json", 413, "179c8399aaa82bed2992f895e0f409b31b597619"),
        new("dtcg-test-suite/tests/2025.10/format/negative/borders/border-wrong-color-type.json", 344, "4756ae14f20d60151f10a2279e67bc50b70ca645"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-alpha-out-of-range.json", 312, "8c43554e573bffa0aace787e4c130f2f43046e09"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-component-out-of-range.json", 306, "562d6fc4b9f2884dd228e228f3bcbcd7c0878ef0"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-components-not-array.json", 340, "8406d28f27ade6544d100ed18092b8d35dd8e09d"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-hex-not-string.json", 302, "38c04b6855142d6d3098f2fa70a15454b0d5042e"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-hex-with-alpha.json", 342, "f037a5c1c2e4268af9817f0e78a776a2d948dd5e"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-hex-wrong-format.json", 305, "01e137c79a3a261d97a590c7e783a4a33f5f7069"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-hsl-hue-equals-360.json", 295, "9dd5486ffbd59367e77d80356ce2a5c93f46c527"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-hsl-negative-lightness.json", 272, "63b68aaff32a064a1498e4dc95acf9a3f16b52ff"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-hsl-saturation-over-100.json", 307, "de04292b91e55711fa56e6c609439597930504cf"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-lab-lightness-over-100.json", 303, "50b840addd84debc47998e5b2fe68d03f62ea9f8"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-lch-negative-chroma.json", 269, "82f9329c8d02e27d44a7bac99118f315e657a0d8"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-missing-colorSpace.json", 256, "0883f94e0f2b8b28db3c0746b451120450e5d68c"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-missing-components.json", 250, "543e3816544aa33a19bcfed20810e89c9323f8b1"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-mixed-none-and-invalid.json", 315, "97fdc70d88fc8935323aa62cf8e0be60d4dc4964"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-negative-alpha.json", 281, "29f368dcdee4a99edb61027050ff39c60ad8060c"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-negative-component.json", 272, "4cbeaec5511b956c518d5ad2486073ee7673645b"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-oklab-lightness-over-1.json", 305, "6cb95cda50cc148e8a49d2be6cb1b51591b04a4c"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-oklch-hue-equals-360.json", 301, "94d83ed70c0be18acbb1e990bc843ec67eb53313"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-unknown-colorSpace.json", 280, "0d20fb75c2c0046adbc73a788b39cd4115639a97"),
        new("dtcg-test-suite/tests/2025.10/format/negative/colors/color-wrong-component-count.json", 278, "bdd4e66b8b4aee340f6e3ab920e3d631804abdbe"),
        new("dtcg-test-suite/tests/2025.10/format/negative/cubicBezier/cubicBezier-negative-x.json", 246, "ff6dfae8c49df6197e925dab7f534b5ced1774f2"),
        new("dtcg-test-suite/tests/2025.10/format/negative/cubicBezier/cubicBezier-string-value.json", 257, "13179e0107cb609cf36712406d35006f7d4d0a47"),
        new("dtcg-test-suite/tests/2025.10/format/negative/cubicBezier/cubicBezier-wrong-length.json", 234, "a15903c324618d0b3ab7d139b736749a4f46e22e"),
        new("dtcg-test-suite/tests/2025.10/format/negative/cubicBezier/cubicBezier-x-out-of-range.json", 277, "0d8049a6d19b1e0ff39f97354c670a397eede7f0"),
        new("dtcg-test-suite/tests/2025.10/format/negative/dimensions/dimension-missing-unit.json", 244, "ae89754d02766c647febb71547a28e1c3f217f2a"),
        new("dtcg-test-suite/tests/2025.10/format/negative/dimensions/dimension-missing-value.json", 246, "5b2eb3b4fb35cd6c863382ecb7bfa41de69accb4"),
        new("dtcg-test-suite/tests/2025.10/format/negative/dimensions/dimension-string-value.json", 272, "656ebcaffd1d7e01dd045d1200e53fbf92c749ba"),
        new("dtcg-test-suite/tests/2025.10/format/negative/dimensions/dimension-wrong-unit.json", 292, "1f5b32e7b17deffed4e8edb1a08a5eb4c48d1a7f"),
        new("dtcg-test-suite/tests/2025.10/format/negative/durations/duration-missing-unit.json", 242, "87e323a2c9d8634128e4370601cc86a7a8e5af28"),
        new("dtcg-test-suite/tests/2025.10/format/negative/durations/duration-missing-value.json", 243, "147b413618daff619588c1854c20970d803fd191"),
        new("dtcg-test-suite/tests/2025.10/format/negative/durations/duration-wrong-unit.json", 288, "5a456ab334487342aecad2e25b1d3a06ce79a319"),
        new("dtcg-test-suite/tests/2025.10/format/negative/fontFamily/fontFamily-array-with-number.json", 265, "9d11eadd82e2e508aeee1765df55c3d13ac291e3"),
        new("dtcg-test-suite/tests/2025.10/format/negative/fontFamily/fontFamily-number.json", 246, "3eff57773420aabc639d0a85f0e5df81fa449090"),
        new("dtcg-test-suite/tests/2025.10/format/negative/fontWeight/fontWeight-out-of-range-high.json", 251, "533d18ee1b61d0141a61bbe389abe987cfc7fd3f"),
        new("dtcg-test-suite/tests/2025.10/format/negative/fontWeight/fontWeight-out-of-range-low.json", 246, "eadfae86ccf69cd4b7339ea8e1fba59af5aafa27"),
        new("dtcg-test-suite/tests/2025.10/format/negative/fontWeight/fontWeight-unknown-string.json", 240, "0532f9d87838ee5acc965d44bf399c6a5a05fbaa"),
        new("dtcg-test-suite/tests/2025.10/format/negative/fontWeight/fontWeight-wrong-case.json", 247, "99996ed7c416a43c2b3cdaee4fb542ffe3361dca"),
        new("dtcg-test-suite/tests/2025.10/format/negative/gradients/gradient-empty-array.json", 218, "618ba2dc875fe9830e2dacdb7cad94e62635bcf6"),
        new("dtcg-test-suite/tests/2025.10/format/negative/gradients/gradient-missing-color.json", 402, "15b24dc0bcc4852907391b67d478558475b7bd66"),
        new("dtcg-test-suite/tests/2025.10/format/negative/gradients/gradient-missing-position.json", 478, "cac8656631bfcfa35d31c553b00b27822adff56b"),
        new("dtcg-test-suite/tests/2025.10/format/negative/gradients/gradient-position-string.json", 373, "ac5ca4608266ca7af28e55741ccc872abdc053c5"),
        new("dtcg-test-suite/tests/2025.10/format/negative/group/both-value-and-children.json", 393, "287543e9d17d512dde07335d18a69f1f4f46baad"),
        new("dtcg-test-suite/tests/2025.10/format/negative/group/circular-extends.json", 563, "2aaac8052eaf561947a7c96b59254731d93b5c83"),
        new("dtcg-test-suite/tests/2025.10/format/negative/group/extends-nonexistent.json", 346, "e4ad5ef74f38035eeb8027f37cc9f19d57ac5643"),
        new("dtcg-test-suite/tests/2025.10/format/negative/group/extends-token.json", 499, "fa8e2d28c17112631821162079d53ab52634e711"),
        new("dtcg-test-suite/tests/2025.10/format/negative/metadata/deprecated-number.json", 311, "235c8e3b7f8e1131b5a64cb871648ab7e700c20e"),
        new("dtcg-test-suite/tests/2025.10/format/negative/metadata/deprecated-object.json", 340, "ace6ab1eb35d70ca12870daaa124af37964b21c9"),
        new("dtcg-test-suite/tests/2025.10/format/negative/metadata/description-not-string.json", 310, "d9efcd46af5515ecaed4f1084a4e017185c4aead"),
        new("dtcg-test-suite/tests/2025.10/format/negative/metadata/extensions-not-object.json", 328, "75000a8303ba8bc82cf5a4eeaaf34f53128a485a"),
        new("dtcg-test-suite/tests/2025.10/format/negative/metadata/token-missing-type.json", 265, "fd70683d8abc53d41c9821871a0666c910d2f1f6"),
        new("dtcg-test-suite/tests/2025.10/format/negative/metadata/type-not-string.json", 322, "b6cfe87d524afcbf2a75e700e0099bea95cb88a4"),
        new("dtcg-test-suite/tests/2025.10/format/negative/metadata/type-unknown.json", 230, "c7b14a8de13574d8a9463c3978e05955b9b40036"),
        new("dtcg-test-suite/tests/2025.10/format/negative/metadata/unsupported-dollar-property.json", 320, "a1a9aa53edaf1a07f6301c35b4d955b1db0f9357"),
        new("dtcg-test-suite/tests/2025.10/format/negative/metadata/value-null.json", 202, "e5fa9d460f3900ff482c7803350df5066af86af3"),
        new("dtcg-test-suite/tests/2025.10/format/negative/numbers/number-object.json", 249, "1bff4a2802166d78ab1d12f9a4fcb173dfe5a43f"),
        new("dtcg-test-suite/tests/2025.10/format/negative/numbers/number-string.json", 226, "1c645de47ac12fcd6c635040d3b03c336b7401c9"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/circular-reference-chain.json", 477, "988e399fd09e58a2c5ac60f43b93fa7c7cbf0ae1"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/color-curly-brace-in-subvalue.json", 419, "e30b5ae9b80bc6f50154f4d23b11e4679e4df6c0"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/composite-json-pointer-missing-required.json", 532, "aa7d1e16eabc3785b81729525ef5f8c4dfe0a9c6"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/composite-ref-to-number-for-dimension.json", 501, "cf2343feb69189d22d8cbecbd579a069600a8749"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/composite-ref-to-partial-color.json", 752, "b48583c84b0c970b2ac429c6897ed4995d79b537"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/composite-ref-wrong-subvalue-type.json", 728, "23c5ed936c686c7dc4597dc83e7f2c1bcc3d6a01"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/cubicBezier-curly-brace-in-subvalue.json", 368, "bb45bcbae1c3d77d95d224b1aad06fb15499153d"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/dimension-curly-brace-in-subvalue.json", 393, "4325c9bf882b5ef405a48c5a69bb8f58aa5c8f70"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/duration-curly-brace-in-subvalue.json", 391, "b39705fa20e8222a54e4acb37bd957bc7b357ac7"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/gradient-ref-to-non-gradient-stop.json", 455, "bd4ec42b22008e411ea3599e48b014db3a60247f"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-array-as-string.json", 424, "ea847af3fa484c594cb29d30c9798cb08ab19269"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-circular-with-ref.json", 234, "2d025d14ce3fc3c7de1f41cdbc8c189307b9ae64"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-double-slash.json", 227, "8ae9c5bc327df586ad44e3f9881575b60431aed8"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-empty-path.json", 208, "8436f562e0f2224d60b31c0d11c8a4828c0bdb8a"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-incomplete-dimension.json", 443, "f3c7faa995b6528afaf2a2985cd9cece306c9944"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-malformed-syntax.json", 232, "4357415c8b53ef9153221780f6f766d906765948"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-missing-hash.json", 223, "6414009a4c88f89d243eac91b2e49d54a5fc96e7"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-missing-value.json", 392, "7bfff92c2bd86e4a33dedafe9bb64166b2803ce7"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-mixed-ref-syntax.json", 251, "6fcd9dc94d2109aced46494509d3e8928820bdc9"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-negative-array-index.json", 398, "fe8036b9c6813eb41aae7f4b4135526e3168902b"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-nonexistent.json", 220, "3c59d74acb4b0f28451bed3f825b9c9b535e7ca7"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-space-in-path.json", 245, "306522c6a3272f1a0281ced2d8491dbe4da4a8ed"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-to-description.json", 437, "108493b7ea28d631320c165ee799e46ffea69cf3"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-to-group.json", 387, "785d6bd88e21567b2b016793f58994e2b0f81714"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-to-metadata.json", 399, "2bacf1b5d54940fc2ec9d23f538aec2d737f8255"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-trailing-slash.json", 377, "b840f9f3369bd601b9c3a7f7a0ed0740d49129dd"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-type-mismatch.json", 434, "5c2307269893459f95135423f65c8f4c7db2f67e"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-wrong-array-index.json", 398, "cfeeb526c77a52cfffa5ef50beee1ee05c3f5dd6"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-wrong-property.json", 765, "8567c21c98e8d2102b42f1cbc423e63ed65dcbd6"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/json-pointer-wrong-separator.json", 242, "12b4d7e8a839daf53191359301e5460d6bad1a85"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/ref-and-value-both-present.json", 463, "d4475e4338433dcf87a5cb0dea643bb8ddf09c11"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/reference-empty.json", 202, "5b2c5c8da58c02aafc4749006b6466314ed5583a"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/reference-nonexistent.json", 223, "8fa191b6396c0d60b5a51d01ec7ba69fdf4e1710"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/reference-syntax-missing-brace.json", 219, "6486ae88328209d09f9bb7c3312a072f19ce3dd4"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/reference-to-wrong-subvalue.json", 422, "d665fdc11d3e9c74230b5dbd540695ba4112e2ec"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/reference-type-mismatch.json", 393, "7a6128b365c308440dbc9dfbfa901de6a2784f96"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/reference-with-spaces.json", 236, "34f057f29764785412ea35b1b680b383d724aa64"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/self-reference.json", 222, "74a9c44cc2b996970a62763a62d72334c5c84362"),
        new("dtcg-test-suite/tests/2025.10/format/negative/references/stroke-dashArray-ref-wrong-type.json", 468, "fd691f9386286d87e4be648427caabc574fb33de"),
        new("dtcg-test-suite/tests/2025.10/format/negative/shadows/shadow-array-with-non-object.json", 682, "e69a9ff5344c656d11e1f7c399147eedf5cf3322"),
        new("dtcg-test-suite/tests/2025.10/format/negative/shadows/shadow-missing-blur.json", 510, "91c1819c428fdaa83f559750eb86608ffb11866c"),
        new("dtcg-test-suite/tests/2025.10/format/negative/shadows/shadow-missing-color.json", 489, "a6bd6943a5be3b621d419f0d85123f41ff08a741"),
        new("dtcg-test-suite/tests/2025.10/format/negative/shadows/shadow-missing-offsetX.json", 510, "e35c2cbb35bdc8cb37f977f5a3b158079322022d"),
        new("dtcg-test-suite/tests/2025.10/format/negative/shadows/shadow-missing-offsetY.json", 510, "0f475339f06faf928169248a92f8d52bf68c2c18"),
        new("dtcg-test-suite/tests/2025.10/format/negative/shadows/shadow-missing-spread.json", 510, "e28e383bdb28d0b939365d3f6404b207122d4140"),
        new("dtcg-test-suite/tests/2025.10/format/negative/shadows/shadow-wrong-inset-type.json", 615, "c327020725cb43f4f20a7cd29a7515b7b5f40019"),
        new("dtcg-test-suite/tests/2025.10/format/negative/strokeStyles/strokeStyle-dashArray-non-dimension.json", 305, "456a3a8e6de39025d070264a3119b30bef2936af"),
        new("dtcg-test-suite/tests/2025.10/format/negative/strokeStyles/strokeStyle-empty-dashArray.json", 263, "149f1e58106db8bc6411a4ba3f8a195ed5c27f29"),
        new("dtcg-test-suite/tests/2025.10/format/negative/strokeStyles/strokeStyle-missing-dashArray.json", 270, "b16f3919ed8a50c6975730a6279c3af46874cd7e"),
        new("dtcg-test-suite/tests/2025.10/format/negative/strokeStyles/strokeStyle-missing-lineCap.json", 337, "dfbfbdebfd3e44fed0b52390be215f0c925a1296"),
        new("dtcg-test-suite/tests/2025.10/format/negative/strokeStyles/strokeStyle-unknown-string.json", 236, "b709878916d1c0b02b31435819fd60d8fd06ecee"),
        new("dtcg-test-suite/tests/2025.10/format/negative/strokeStyles/strokeStyle-wrong-lineCap.json", 356, "41fb0a287fb77dd2bc079ff70300e2a2525ac4ed"),
        new("dtcg-test-suite/tests/2025.10/format/negative/token-name/token-name-curly-brace.json", 307, "525fceabc7db4123225f6af8537dba155d5de344"),
        new("dtcg-test-suite/tests/2025.10/format/negative/token-name/token-name-period.json", 301, "2e1468126e1bcbc6cf4d899f2a3f659297d7cac7"),
        new("dtcg-test-suite/tests/2025.10/format/negative/token-name/token-name-starts-with-dollar.json", 299, "94d14b923930c857afcd121672d271f7c87a8bc9"),
        new("dtcg-test-suite/tests/2025.10/format/negative/transitions/transition-missing-delay.json", 337, "05aabebce0ff060ad38fe86f3cf27f5dd57b309b"),
        new("dtcg-test-suite/tests/2025.10/format/negative/transitions/transition-missing-duration.json", 337, "6da58d498ae3896302f8aedde71e425ca1e91372"),
        new("dtcg-test-suite/tests/2025.10/format/negative/transitions/transition-missing-timingFunction.json", 375, "649552eaf50aaafb4a6b6e95b09a41f7e3ac8dcb"),
        new("dtcg-test-suite/tests/2025.10/format/negative/typography/typography-composite-dimension-wrong-type.json", 434, "73676b38934e1e8b26cd11cc7bee325cce2a850a"),
        new("dtcg-test-suite/tests/2025.10/format/negative/typography/typography-lineHeight-wrong-type.json", 525, "85ae216dbf8b121fca91a79a6035defc23647f5a"),
        new("dtcg-test-suite/tests/2025.10/format/negative/typography/typography-missing-fontFamily.json", 427, "ee88d3afdde08aa68d6b45c1b1abb5e579f468d5"),
        new("dtcg-test-suite/tests/2025.10/format/negative/typography/typography-missing-fontSize.json", 389, "88026d677eb0732c39f43ff64119f59f9e2c431c"),
        new("dtcg-test-suite/tests/2025.10/format/negative/typography/typography-missing-fontWeight.json", 436, "eaed8d4d0b8115415dce155ee1273fe9b2b85de0"),
        new("dtcg-test-suite/tests/2025.10/format/negative/typography/typography-missing-letterSpacing.json", 389, "b0f6e0cbfe73c6b84632d094b1413fcc08039622"),
        new("dtcg-test-suite/tests/2025.10/format/negative/typography/typography-missing-lineHeight.json", 438, "a71174e50240cec2a89c6c262702e7fe735233d7"),
        new("dtcg-test-suite/tests/2025.10/format/positive/borders/border-basic.json", 391, "c44f3bc674852288aff14218befff46118b6f226"),
        new("dtcg-test-suite/tests/2025.10/format/positive/borders/border-custom-dash.json", 602, "5553541c1dd4dcbd87688499882ca82ef95ae065"),
        new("dtcg-test-suite/tests/2025.10/format/positive/borders/border-dashed.json", 390, "17abcb416e6528bf90354e741faef18dedd68bcc"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/a98-rgb.json", 265, "3103f216f03ce9f6fec1580449b3f904d1d94b0f"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/alpha-fully-transparent.json", 291, "b4a7f2546c82c8403845d5929ab00cf133b11064"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/display-p3.json", 278, "155791af15d732b12673d3e48d9ad63a44043b64"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/hsl-basic.json", 255, "a42a479c66097f624902f3eb177680924c200c60"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/hsl-with-none.json", 282, "88af292afa2210674bd030dcc9c24dc4eea6883b"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/hwb-basic.json", 255, "6c7318fce5a918004c3bb8a95ecf30da54ed25bc"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/lab-basic.json", 263, "a3240982f28d9ee1806f5dd3baecf15402cbb0c7"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/lch-basic.json", 264, "4a63307ccb57d0f6947e3292a7a77611c336fc90"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/oklab-basic.json", 280, "b0c36b04f30bf873d627cfc596ffb508185414a8"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/oklch-basic.json", 271, "817bcbb516144fffa9822db28a7a9ef4eae45824"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/prophoto-rgb.json", 275, "123d2ec2eec9f49ecae6ada74458bb47c43fdda4"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/rec2020.json", 265, "9d522a332b764845ec7db50602c159b16386db7d"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/srgb-basic.json", 246, "a85cf892a3696f356f892610eedbc8c21f1d7873"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/srgb-linear.json", 273, "76495dae506433494d5f09e596526cf76b459d5e"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/srgb-with-alpha.json", 288, "f930262b27193c3d46c5e1d44134ac1fa6cdffd1"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/xyz-d50.json", 273, "bced206133ef8373f6e2d0f995708f88664be99f"),
        new("dtcg-test-suite/tests/2025.10/format/positive/colors/xyz-d65.json", 274, "f0d91267531fe49d0dedb9191de2ee9ca63b3526"),
        new("dtcg-test-suite/tests/2025.10/format/positive/cubicBezier/basic.json", 227, "0a1f38106aa1008179024c210f5a4b346e8a2cbf"),
        new("dtcg-test-suite/tests/2025.10/format/positive/cubicBezier/extreme-values.json", 248, "171ff4e7c40978f4d1c7bfe49caf9787e453afd1"),
        new("dtcg-test-suite/tests/2025.10/format/positive/dimensions/extreme-dimension-values.json", 416, "f8ed95cf78eb1fa6e57356b1a57bf8dae2514de1"),
        new("dtcg-test-suite/tests/2025.10/format/positive/dimensions/fractional-value.json", 249, "09747c6d51fa24019615435b347bcd2fa2fe5e61"),
        new("dtcg-test-suite/tests/2025.10/format/positive/dimensions/px-basic.json", 241, "aa5fa7609d632ea1d960bcc106d688076506947e"),
        new("dtcg-test-suite/tests/2025.10/format/positive/dimensions/rem-basic.json", 239, "6c4f7cb5654b8c23460a0a53d1ced5f54a24056f"),
        new("dtcg-test-suite/tests/2025.10/format/positive/dimensions/zero-value.json", 240, "9830ad624b2e9dac15578d442831021d753da551"),
        new("dtcg-test-suite/tests/2025.10/format/positive/durations/fractional-seconds.json", 246, "dbcf080e993343ca471d5bc70c85307a7707ece5"),
        new("dtcg-test-suite/tests/2025.10/format/positive/durations/milliseconds.json", 239, "0a07d387e999e1730bef970978aa6d6354534c49"),
        new("dtcg-test-suite/tests/2025.10/format/positive/durations/seconds.json", 233, "323317ff4e02325b16631571ab9cba7e39ec4586"),
        new("dtcg-test-suite/tests/2025.10/format/positive/durations/zero-ms.json", 244, "1b2ba8af70f1f8b004835a033f0a5dc09492876b"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontFamily/family-array.json", 244, "13330be88bf226daaf4d92b38008a3fe60c6139a"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontFamily/family-single-element.json", 218, "0de6190d202c8df5d31df949ebfdea50c1c1d00e"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontFamily/family-string.json", 217, "b804c2bb03575cefbb72b9679ee3941f32890c2b"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontWeight/extreme-font-weights.json", 314, "a3999e72ead1ce9005b65e66dd390f93dc330059"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontWeight/weight-black.json", 207, "ab6c0a50a29344786ad2593e40e69b7f1317ce27"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontWeight/weight-extra-bold.json", 217, "ada06bc3fb40410bac530852f9143ea4aaeb074c"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontWeight/weight-hairline.json", 213, "024f6c6a5f18d9eeacc45b61bc67a815f84fddc2"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontWeight/weight-numeric.json", 204, "7f06f86e2ba57448e3929c893854b19c46d6ae70"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontWeight/weight-string.json", 208, "781d9b122de58a7acad107e14321f8cc3aec42e9"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontWeight/weight-thin.json", 205, "7f454e0de36baf171339f2e3d588bcb6b6fe1405"),
        new("dtcg-test-suite/tests/2025.10/format/positive/fontWeight/weight-ultra-black.json", 219, "00881dacab455e857b6ca53158dc84a80d1bc642"),
        new("dtcg-test-suite/tests/2025.10/format/positive/gradients/gradient-basic.json", 480, "d15b737197601b11e96d8748f17b7e47c7cea2f2"),
        new("dtcg-test-suite/tests/2025.10/format/positive/gradients/gradient-missing-start.json", 490, "a931c3e73373306d77b85127242bb7eee1d533a0"),
        new("dtcg-test-suite/tests/2025.10/format/positive/gradients/gradient-single-stop.json", 345, "55b01a1123690845d46eee731b4f382e0ab4941d"),
        new("dtcg-test-suite/tests/2025.10/format/positive/gradients/gradient-three-stop.json", 613, "6fabe06618974345486311f555f2dfb30a5bb42c"),
        new("dtcg-test-suite/tests/2025.10/format/positive/group/empty-group.json", 159, "9cb8e49bb44e0e42521f299eec917570d0a7b164"),
        new("dtcg-test-suite/tests/2025.10/format/positive/group/extends-nested-override.json", 580, "68fb67ae42e231ba638b95f8ae4fda06d782e0e3"),
        new("dtcg-test-suite/tests/2025.10/format/positive/group/group-extends.json", 589, "b9503178ba82f246e0300b345744d12c76494fd7"),
        new("dtcg-test-suite/tests/2025.10/format/positive/group/multi-level-extends.json", 756, "0f79f2c1f4ce85e13d3c0bcc25fab92d4ce83b58"),
        new("dtcg-test-suite/tests/2025.10/format/positive/group/nested-groups.json", 414, "3b6b838d97d0789b14263797f111c57ca1201c65"),
        new("dtcg-test-suite/tests/2025.10/format/positive/group/root-token.json", 521, "24d481fbb5d4343f2a3c4fc013e994960955124b"),
        new("dtcg-test-suite/tests/2025.10/format/positive/group/type-inheritance.json", 412, "d08e8c99078e34a608f1ff4acf0873f86cffa562"),
        new("dtcg-test-suite/tests/2025.10/format/positive/metadata/deprecated-boolean.json", 286, "fc6b8c1e867abf2c84301bb9f946d959f4a2d3db"),
        new("dtcg-test-suite/tests/2025.10/format/positive/metadata/deprecated-string.json", 302, "12dbd0197872890cd98c5cda209f242c2a8d301b"),
        new("dtcg-test-suite/tests/2025.10/format/positive/metadata/with-extensions.json", 375, "128d476daaf0359ebf6eec7d46d1a8463397ede7"),
        new("dtcg-test-suite/tests/2025.10/format/positive/numbers/negative.json", 188, "cb2238bcba5b69e460a68d57006075343649d32c"),
        new("dtcg-test-suite/tests/2025.10/format/positive/numbers/positive.json", 189, "b827c244beb22c502a8e007fd6c8ffc1283821bc"),
        new("dtcg-test-suite/tests/2025.10/format/positive/numbers/zero.json", 183, "8f236b6c85f159be8cf580cd6465fa0e934f3ccb"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/chained-reference.json", 503, "3df7f4a003cac84a3de6e08c7cafaeca9fda9a39"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/color-components-array-ref.json", 460, "aa7756ad300d9552c214f55cf667dcff177295f2"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/color-components-ref-hsl.json", 483, "ed61a1c180d0b0d853383777c0500a337ed5d531"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/composite-subvalue-refs.json", 886, "bfeb15a977b42e22da93350832c954b6f5c8f41b"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/composite-with-refs.json", 804, "66c0b0e023f546f14eea24408cba53752755eef8"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/cross-composite-refs.json", 953, "b5c1803e9ed252a930d07c54cb83b69b3d6d0606"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/curly-brace-alias.json", 403, "7f78c4e4b02e6b2a664735542cf667689a1a5a2d"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/gradient-array-refs.json", 814, "6058cf8b6ce0614d8a35f17042749879fe3af6d1"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/json-pointer-basic.json", 395, "c63665494c50859f7a025022dd030f1eea2f7179"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/json-pointer-subproperty.json", 430, "9127df07c2dd01ad4a4229cf0f4da31a978584ff"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/multi-source-composite.json", 1780, "91ecf51d03f9d8385d1a2961a4dda6053f7a0c9c"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/nested-composite-refs.json", 1322, "fc9fa253513369aeaa9a80985999d963da49eb71"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/strokestyle-dasharray-ref.json", 550, "2c3f08dadbc902eff1ac51562e5c4064522c92aa"),
        new("dtcg-test-suite/tests/2025.10/format/positive/references/typography-property-refs.json", 1244, "30426ccb5872f411b46b9e922b8c19a2d7ba25df"),
        new("dtcg-test-suite/tests/2025.10/format/positive/shadows/shadow-array.json", 1044, "a2a6e26d6133a41bc715350a09eb5ea7878b78dc"),
        new("dtcg-test-suite/tests/2025.10/format/positive/shadows/shadow-basic.json", 572, "807f5ae60786c2da95b62746e031fc208d20462f"),
        new("dtcg-test-suite/tests/2025.10/format/positive/shadows/shadow-with-inset.json", 587, "a67f8299bccfc117fc7d0706e819e69cca08a974"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/custom-dash-butt-cap.json", 404, "a27f0e18ada2f57dfa905168190ae76554400ac8"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/custom-dash-square-cap.json", 408, "80d223a865da8bc651c4613dbca5f7956b8abaa4"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/custom-dash.json", 406, "937707cf484f8e7de953d73a99809b87f1f5dbd2"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/dashed.json", 212, "c800652ea2a6d8cf12a6ef0f84aa5ca149fcd6b5"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/dotted.json", 212, "dd89f4159351d57a47bd304214e5ba26f3b36a47"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/double.json", 212, "c84ecf092a158db1c25ff26dcdb2e122fe4e17af"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/groove.json", 212, "a36646c730b819ba1a299fef4af2d169ca6bfbf7"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/inset.json", 210, "0c8e79f67c348eabbf47d820bd3bbc94521b1a69"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/outset.json", 212, "4e7d17cb3036a39bdb345100375a893cc5af6790"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/ridge.json", 210, "b21e1e1a94c751928a955228ddd6098e336c747b"),
        new("dtcg-test-suite/tests/2025.10/format/positive/strokeStyles/solid.json", 210, "81f17d762effe5802798084d038ae14aaa366321"),
        new("dtcg-test-suite/tests/2025.10/format/positive/transitions/transition-basic.json", 412, "ae4f8994a52d331f32abc0c8b8d627bc468ca06d"),
        new("dtcg-test-suite/tests/2025.10/format/positive/transitions/transition-with-delay.json", 386, "133b166e99e993c53e490e6f17645d07736089d1"),
        new("dtcg-test-suite/tests/2025.10/format/positive/typography/typography-basic.json", 451, "17d879d72ed9d474a2ca9d12b1a0732c2f839f45"),
        new("dtcg-test-suite/tests/2025.10/format/positive/typography/typography-negative-letterspacing.json", 448, "1239ddf404db8c820f24e348028aa90087cca47c"),
        new("dtcg-test-suite/tests/2025.10/format/positive/typography/typography-rem-fontsize.json", 440, "444eb5eef3ddc166aa47e49677aafe0ce031a266"),
        new("dtcg-test-suite/tests/2025.10/format/positive/typography/typography-string-weight.json", 453, "10dc3e1a7f13a89a67c03c2888d56fd027f20bc6"),
    ];

    /// <summary>The Terrazzo files the corpus plan names, each under its upstream path.</summary>
    public static IReadOnlyList<VendoredFile> Terrazzo { get; } =
    [
        new("terrazzo/packages/cli/test/fixtures/format/input.json", 16763, "1efe9fbaf62e8ed3e90dce150733edb594f4e31c"),
        new("terrazzo/packages/plugin-css/test/fixtures/mode-type-boolean/tokens.json", 212, "5c5cc368b92a2331e3bdd52dff790f2ce57a065e"),
        new("terrazzo/packages/plugin-css/test/fixtures/mode-type-string/tokens.json", 145, "45140a2545b21b0afe489aaa679b2331ca249e3f"),
        new("terrazzo/packages/plugin-css/test/fixtures/mulitiple-outputs/src/breakpoints.json", 759, "861b0d23ff2d0ab342542f0886d7422af50d8ae7"),
        new("terrazzo/packages/plugin-css/test/fixtures/option-mode-selectors-chained-selector/tokens.json", 2451, "23e890c13e436534d4c39a414663ba64b85a5550"),
        new("terrazzo/packages/plugin-css/test/fixtures/type-typography-sibling-alias-legacy/tokens.json", 1264, "bf53f4993dce862176efb66b238230d7f3140408"),
        new("terrazzo/packages/plugin-tailwind/test/fixtures/descriptions/tokens.json", 1350, "1f7af34b2d63d4dc33689223c860f2bd6968e67a"),
        new("terrazzo/packages/plugin-vanilla-extract/test/fixtures/figma-sds-legacy/figma-sds.tokens.json", 52461, "7743e6330df65f3e57224d854b806489f9de0805"),
        new("terrazzo/packages/plugin-vanilla-extract/test/fixtures/github-primer-legacy/github-primer.tokens.json", 164899, "18d32f4551b0b4b5267abeb7aebb384c15c53f9d"),
    ];

    /// <summary>Every vendored file, all sets.</summary>
    public static IReadOnlyList<VendoredFile> All { get; } = [.. DtcgTestSuite, .. Terrazzo];
}

/// <summary>One vendored file's recorded upstream identity.</summary>
internal sealed class VendoredFile
{
    public VendoredFile(string name, int length, string blobId)
    {
        Name = name;
        Length = length;
        BlobId = blobId;
    }

    /// <summary>The fixture's path relative to <c>Fixtures/</c>, with <c>/</c> separators.</summary>
    public string Name { get; }

    /// <summary>The upstream file's length in bytes.</summary>
    public int Length { get; }

    /// <summary>The upstream git blob id (lowercase hex SHA-1 of <c>"blob &lt;length&gt;\0"</c> followed by the bytes).</summary>
    public string BlobId { get; }

    public override string ToString() => Name;
}
