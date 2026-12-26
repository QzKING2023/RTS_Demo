"""读取 AtlasProductionRecordTests 的 NUnit XML，直接对照实际策略和经济系统输出。"""

import json
import struct
import sys
import unittest
import xml.etree.ElementTree as ET

from ml.phase3.production_record import decode_record


def _single(value):
    return struct.unpack("<f", struct.pack("<f", value))[0]


class ProductionRecordTests(unittest.TestCase):
    def test_unknown_version(self):
        for version in (2, True, "1"):
            with self.assertRaisesRegex(ValueError, "version"):
                decode_record(json.dumps({"version": version}))

    def test_duplicate_key(self):
        with self.assertRaisesRegex(ValueError, "重复键"):
            decode_record('{"version":2,"version":1}')

    def check_case(self, data):
        product, status, mass, energy = data["choice"].split()
        product = int(product)
        inputs = data["input"].split()
        names = ("massGeneration", "energyGeneration", "massSpent", "energySpent", "massStored", "energyStored")
        view = dict(zip(names, map(float, inputs[:6]), strict=True))
        view.update(tier=int(inputs[6]), module=int(inputs[7]))
        submitted = status == "Submitted"
        cmd = json.loads(data["command"]) if submitted else None
        expected = dict(version=1, rules="test-r1", map="test-44x16", split="test", policy="choice-v1",
                        source="RtsDemo.Tests.AtlasProductionRecordTests+Choice", match="match-17",
                        ownerVersion=3, sequence=1, tick=1, factory=2, seat=0, task="production",
                        status=status, opportunity=True, observation=[view], candidates=[111, 113, 123, 124],
                        selected=[product], reservedMass=float(mass), reservedEnergy=float(energy),
                        order=cmd["NewOrderId"] if submitted else 0, command=[cmd] if submitted else [], receipt=[])

        def compare(line):
            actual = decode_record(line)
            # Unity 与 .NET 可能为同一单精度值选用不同的小数位数。
            for row in (expected, actual):
                for obs in row["observation"]:
                    for name in names:
                        obs[name] = _single(obs[name])
                for name in ("reservedMass", "reservedEnergy"):
                    row[name] = _single(row[name])
            self.assertEqual(actual, expected)

        compare(data["decision"])
        if submitted:
            tick, factory, order, unit, reason = data["economy"].split()
            expected["receipt"] = [dict(tick=int(tick), factory=int(factory), order=int(order),
                                        product=int(unit), rejection=reason, created=[int(order)])]
            compare(data["settled"])
            if product == 111:
                swapped = json.loads(data["settled"])
                swapped["candidates"][:2] = [113, 111]
                row = decode_record(json.dumps(swapped))
                self.assertEqual((row["selected"][0], row["command"][0]["TargetUnitId"],
                                  row["receipt"][0]["product"]), (111, 111, 111))
                swapped["receipt"][0]["order"] += 1
                with self.assertRaisesRegex(ValueError, "order"):
                    decode_record(json.dumps(swapped))
            expected.update(sequence=2, tick=int(data["busyTick"]), status="Occupied", opportunity=False,
                            observation=[], candidates=[], selected=[], reservedMass=0, reservedEnergy=0,
                            order=0, command=[], receipt=[])
            compare(data["busy"])
        return product

    def check_xml(self, path):
        products = []
        for case in ET.parse(path).iter("test-case"):
            if "AtlasProductionRecordTests.ReadBackProduction(" not in case.get("fullname", ""):
                continue
            self.assertEqual(case.get("result"), "Passed")
            lines = case.findtext("output", "").splitlines()
            data = dict(line.strip().split(" ", 1) for line in lines if " " in line.strip())
            products.append(self.check_case(data))
        self.assertCountEqual(products, [0, 111, 113, 65535])


if __name__ == "__main__":
    ProductionRecordTests().check_xml(sys.argv.pop(1))
    unittest.main()
