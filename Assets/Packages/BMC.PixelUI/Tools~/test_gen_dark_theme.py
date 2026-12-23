"""python -m unittest discover -s "Assets/Packages/BMC.PixelUI/Tools~" -p "test_*.py" """
import unittest

import gen_dark_theme as gen

BASE = ".bmc-skin--dotown .row { background-color: #ffffff; color: #000000; }"


class HandwrittenDarkRules(unittest.TestCase):
    def test_not_converted_again(self):
        self.assertEqual(gen.dark_rules(".bmc-skin--dotown.bmc-theme--dark .row { color: #c5d6cd; }"), [])

    def test_generated_rule_leaves_handwritten_properties_alone(self):
        rules = gen.dark_rules(BASE + " .bmc-theme--dark.bmc-skin--dotown .row { background-color: #242e3a; }")
        self.assertEqual(len(rules), 1)
        self.assertIn("color:", rules[0])
        self.assertNotIn("background-color", rules[0])

    def test_other_targets_unchanged(self):
        hand = " .bmc-theme--dark .row--on { color: #ffffff; }"
        self.assertEqual(gen.dark_rules(BASE + hand), gen.dark_rules(BASE))

    def test_grouped_selector_is_split(self):
        rules = gen.dark_rules(".a, .b { color: #000000; } .bmc-theme--dark .a { color: #ffffff; }")
        self.assertEqual([r.split(" {")[0] for r in rules], [".bmc-theme--dark .b"])

    def test_border_color_keeps_the_other_sides(self):
        rules = gen.dark_rules(".a { border-color: #000000; } .bmc-theme--dark .a { border-bottom-color: #ffffff; }")
        self.assertIn("border-top-color", rules[0])
        self.assertNotIn("border-bottom-color", rules[0])

    def test_handwritten_in_another_file(self):
        owned = gen.handwritten([".bmc-theme--dark .a { color: #ffffff; }"])
        self.assertEqual(gen.dark_rules(".a { color: #000000; }", owned), [])


if __name__ == "__main__":
    unittest.main()
