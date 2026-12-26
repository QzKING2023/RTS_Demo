"""阿特拉斯重工通用母厂的单条生产记录。"""

import json

_FIELDS = """version rules map split policy source match ownerVersion sequence tick factory
seat task status opportunity observation candidates selected reservedMass reservedEnergy
order command receipt"""
_NO_TURN = set("""SeatUnavailable NotDue OutsideScope PowerShortage EngineerShortage
UpstreamBusy UpgradePending CommandPending Retooling Occupied""".split())
_CHOICE = {"Waiting", "Rejected", "SubmissionFailed", "Submitted"}
_REJECTIONS = set("""None FactoryUnavailable InvalidRequest SeatUnavailable LineOccupied
InvalidUpgrade DuplicateOrder InvalidProduct InvalidPlacement ModuleMismatch""".split())
_ECONOMY = "massGeneration energyGeneration massSpent energySpent massStored energyStored"


def _require(ok, field):
    if not ok:
        raise ValueError(f"生产记录字段不符 {field}")


def _unique(pairs):
    result = dict(pairs)
    _require(len(result) == len(pairs), "重复键")
    return result


def _fields(obj, names):
    _require(type(obj) is dict and obj.keys() == set(names.split()), names)


def _uint(value, bits=32):
    return type(value) is int and 0 <= value < 1 << bits


def _number(value):
    return type(value) in (int, float) and abs(value) <= 3.4028235e38


def _array(value, size, field):
    _require(type(value) is list and len(value) == size, field)


def decode_record(line: str) -> dict:
    row = json.loads(line, object_pairs_hook=_unique)
    _require(type(row) is dict and type(row.get("version")) is int and row["version"] == 1, "version")
    _fields(row, _FIELDS)
    for name in "rules map split policy source match status".split():
        _require(type(row[name]) is str and row[name].strip(), name)
    for name in "ownerVersion sequence tick factory order".split():
        _require(_uint(row[name]), name)
    _require(_uint(row["seat"], 8) and row["task"] == "production", "seat/task")
    status = row["status"]
    _require(status in _NO_TURN | _CHOICE | {"NoCandidates"}, "status")
    _require(row["opportunity"] is (status not in _NO_TURN), "opportunity")
    ids = row["candidates"]
    called = status in _CHOICE
    _require(type(ids) is list and bool(ids) == called and
             all(_uint(i, 16) and i for i in ids) and len(ids) == len(set(ids)), "candidates")
    _array(row["observation"], int(called), "observation")
    _array(row["selected"], int(called), "selected")
    if called:
        view = row["observation"][0]
        _fields(view, _ECONOMY + " tier module")
        _require(all(_number(view[k]) for k in _ECONOMY.split()), "economy")
        _require(_uint(view["tier"]) and view["tier"] == 1 and
                 _uint(view["module"]) and view["module"] == 1, "tier/module")
        product = row["selected"][0]
        _require(_uint(product, 16) and (product == 0) == (status == "Waiting") and
                 (product in ids) == (status in {"Submitted", "SubmissionFailed"}), "selected")

    submitted = status == "Submitted"
    for name in ("reservedMass", "reservedEnergy"):
        _require(_number(row[name]) and (submitted or row[name] == 0), name)
    _require(bool(row["order"]) == submitted, "order")
    _array(row["command"], int(submitted), "command")
    receipts = row["receipt"]
    _require(type(receipts) is list and len(receipts) <= int(submitted), "receipt")
    if not submitted:
        return row

    cmd = row["command"][0]
    _fields(cmd, "FactorySimId TargetModule TargetUnitId NewOrderId ExitPosition UpgradeBaseTier")
    for key, expected in (("FactorySimId", row["factory"]), ("NewOrderId", row["order"]),
                          ("TargetUnitId", product), ("TargetModule", view["module"]), ("UpgradeBaseTier", 0)):
        _require(_uint(cmd[key]) and cmd[key] == expected, key)
    _fields(cmd["ExitPosition"], "x y")
    _require(all(_number(v) for v in cmd["ExitPosition"].values()), "ExitPosition")
    if receipts:
        response = receipts[0]
        _fields(response, "tick factory order product rejection created")
        for key in ("tick", "factory", "order", "product"):
            expected = product if key == "product" else row[key]
            _require(_uint(response[key]) and response[key] == expected, key)
        reason = response["rejection"]
        _require(type(reason) is str and reason in _REJECTIONS, "rejection")
        created = response["created"]
        _require(type(created) is list and (not created or
                 (reason == "None" and _uint(created[0]) and created == [row["order"]])), "created")
    return row
