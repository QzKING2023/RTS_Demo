"""读取测试专用的逐刻事件。只按同一场的席位、出击轮次和弹号归因。"""
import argparse
import csv
from dataclasses import dataclass, field
import json
from math import dist
from pathlib import Path


@dataclass
class Wave:
    start: int
    task: str
    members: dict = field(default_factory=dict)
    moved: set = field(default_factory=set)
    arrived: set = field(default_factory=set)
    fired: set = field(default_factory=set)
    damage: float = 0
    retreat: str = ""
    retreat_tick: int = 0

    def row(self, seat, number):
        return dict(seat=seat, wave=number, task=self.task, start=self.start,
                    assigned=len(self.members), moved=len(self.moved), arrived=len(self.arrived),
                    fired=len(self.fired), damage=round(self.damage, 2),
                    retreat=self.retreat, retreat_tick=self.retreat_tick or None)


class Seat:
    def __init__(self, team, faction):
        self.team, self.faction = team, faction
        self.live, self.engaged = set(), set()
        self.first_loss = {}
        self.waves, self.orders, self.deliveries, self.delay = {}, {}, {}, {}
        self.peak = self.idle_peak = self.last_move = self.last_delivery = self.last_damage = 0
        self.damage = None
        self.damage_tick = None
        self.traced = False

    def order(self, tick, actor, task, reason, number, x, y, gx, gy, size):
        self.traced = True
        number = int(number)
        position = (float(x) / size, float(y) / size)
        prior = self.orders.get(actor)
        self.orders[actor] = (task, number, (int(gx), int(gy)), position)
        if task == "Regroup" and number in self.waves:
            wave = self.waves[number]
            if not wave.retreat:
                wave.retreat, wave.retreat_tick = reason, tick
        if task not in ("Advance", "Flank") or not number:
            return
        wave = self.waves.setdefault(number, Wave(tick, task))
        start = wave.members.setdefault(actor, position)
        if dist(position, start) >= 1:
            wave.moved.add(actor)
        # 只检查上次真正下达的目标格，不用本次刚选定的目标推断已到场。
        if prior and prior[:2] == (task, number):
            target = tuple(c + 0.5 for c in prior[2])
            if dist(position, target) <= 1:
                wave.arrived.add(actor)
            if dist(prior[3], target) - dist(position, target) >= 0.25 and actor in wave.moved:
                self.last_move = tick

    def snapshot(self, tick, index):
        if self.damage_tick != tick:
            raise ValueError(f"缺少第 {tick} 刻席位 {index} 的账本")
        self.peak = max(self.peak, len(self.live))
        idle = sum(self.orders.get(a, (None,))[0] in ("Hold", "Assemble") for a in self.live)
        self.idle_peak = max(self.idle_peak, idle)
        return dict(tick=tick, seat=index, live=len(self.live), waiting=idle if self.traced else None,
                    fired=len(self.engaged), delivered=len(self.deliveries),
                    damage=round(self.damage, 2))

    def summary(self, tick, index):
        out = self.snapshot(tick, index)
        return dict(out, faction=self.faction, team=self.team, peak=self.peak, first_loss=self.first_loss,
                    peak_waiting=self.idle_peak if self.traced else None,
                    waves=len(self.waves) if self.traced else None,
                    firing_waves=sum(bool(w.fired) for w in self.waves.values()) if self.traced else None,
                    lost_contact=sum(w.retreat == "LostContact" for w in self.waves.values()) if self.traced else None,
                    stalled=sum(w.retreat == "Stalled" for w in self.waves.values()) if self.traced else None,
                    last_progress=self.last_move or None, last_delivery=self.last_delivery or None,
                    last_building_hit=self.last_damage or None, joined=len(self.delay),
                    mean_to_fire_seconds=round(sum(self.delay.values()) / len(self.delay) / 30, 2) if self.delay else None)


def analyze(path):
    seats, types, launches = {}, {}, {}
    timeline, sample_at = [], 300
    end = None
    with path.open(encoding="utf-8-sig", newline="") as f:
        rows = csv.reader(f)
        header, scene, seed, limit, cell, version = next(rows, [None] * 6)
        if header != "config" or float(cell) <= 0:
            raise ValueError(f"缺少对局配置 {path}")
        previous = 0
        for event, stamp, *args in rows:
            if end is not None:
                raise ValueError("终局后仍有记录")
            if event == "seat":
                seats[stamp] = Seat(*args)
                continue
            tick = int(stamp)
            if tick < previous or tick > int(limit):
                raise ValueError(f"模拟刻越界 {path}")
            previous = tick
            while sample_at < tick:
                timeline.extend(s.snapshot(sample_at, i) for i, s in seats.items())
                sample_at += 300
            if event == "end":
                done, winner = args
                if (done not in ("True", "False") or (done == "False" and tick != int(limit))
                        or (done == "True" and winner not in ("0", "1"))):
                    raise ValueError("记录提前结束")
                end = dict(tick=tick, finished=done == "True", winner=int(winner) if done == "True" else None)
                continue
            if event == "delivery":
                actor, = args
                index, kind, _ = types[actor]
                if kind == "mobile":
                    seats[index].deliveries[actor] = seats[index].last_delivery = tick
                continue
            index, actor, *data = args
            seat = seats[index]
            if event == "total":
                seat.damage = float(actor)
                seat.damage_tick = tick
            elif event == "born":
                kind, unit = data
                types[actor] = (index, kind, unit)
                if kind == "mobile":
                    seat.live.add(actor)
            elif event == "loss":
                seat.live.discard(actor)
                if actor in types:
                    seat.first_loss.setdefault(types[actor][2], tick)
            elif event == "eliminated":
                seat.live.clear()
            elif event == "order":
                seat.order(tick, actor, *data, float(cell))
            elif event == "shot":
                kind, shot, target, damage = data
                if kind == "Launch":
                    task, number = seat.orders.get(actor, (None, None))[:2]
                    wave = seat.waves.get(number) if task in ("Advance", "Flank") else None
                    launches[shot] = (index, actor, wave)
                    if actor in seat.live:
                        seat.engaged.add(actor)
                    if actor in seat.deliveries:
                        seat.delay.setdefault(actor, tick - seat.deliveries[actor])
                    if wave:
                        wave.fired.add(actor)
                elif float(damage) > 0:
                    origin, shooter, wave = launches[shot]
                    if (origin, shooter) != (index, actor):
                        raise ValueError("落点与发射记录不符")
                    if target in types and types[target][1] == "building":
                        seat.last_damage = tick
                    if wave:
                        wave.damage += float(damage)
            else:
                raise ValueError(f"未知记录 {event}")
    if not seats or not end:
        raise ValueError(f"对局记录不完整 {path}")
    timeline.extend(s.snapshot(end["tick"], i) for i, s in seats.items())
    return dict(config=[scene, seed, limit, cell, [(i, s.team, s.faction) for i, s in seats.items()]],
                version=version, **end, seats=[s.summary(end["tick"], i) for i, s in seats.items()],
                waves=[w.row(i, n) for i, s in seats.items() for n, w in s.waves.items()], timeline=timeline)


def compare(folder, sources=None):
    sources = sources or [folder / f"{name}.csv" for name in ("baseline", "candidate")]
    results = [analyze(path) for path in sources]
    old, new = results
    if old["config"] != new["config"]:
        raise ValueError("两个版本的地图、种子、时限或席位不一致")
    # 两局的结束时间可能不同。只在相同模拟刻比较共同可观测的指标。
    def moments(result):
        return {(r["tick"], r["seat"]): r for r in result["timeline"]}
    a, b = map(moments, results)
    change = next((dict(baseline=a[k], candidate=b[k]) for k in sorted(a.keys() & b.keys())
                   if any(a[k][f] != b[k][f] for f in ("live", "fired", "delivered", "damage"))), None)
    report = dict(baseline=old, candidate=new, first_sample_difference=change,
                  sources=[str(path.resolve()) for path in sources])
    with (folder / "comparison.json").open("x", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=2)
    lines = ["# 普通对局排查", "", f"{old['config'][0]} · 种子 {old['config'][1]} · 上限 {old['config'][2]} 刻",
             "", "以下为全知诊断。空项表示没有对应记录，未决不能计为验收通过。", ""]
    for label, result, source in zip(("对照", "候选"), results, sources):
        status = "决胜" if result["finished"] else "未决"
        info = source.parent / "run.json"
        revision = json.loads(info.read_text(encoding="utf-8"))["commit"][:10] if info.exists() else ""
        print(label, result["version"], result["tick"], "刻", status)
        lines += [f"## {label}版本 {result['version']} · 第 {result['tick']} 刻{status}", "",
                  f"来源 `{source.parent.name}/{source.name}`　基线 `{revision or '未知'}`", "",
                  "| 席位 | 机动战力峰值 | 集结与留守峰值 | 累计开火人数 | 出击轮次 | 其中开火 | 失联重整 | 受阻重整 |",
                  "|---|---:|---:|---:|---:|---:|---:|---:|"]
        for s in result["seats"]:
            print(f"席位 {s['seat']}  机动战力峰值 {s['peak']}，累计开火 {s['fired']}，"
                  f"推进轮次 {s['waves']}，其中开火 {s['firing_waves']}，失联重整 {s['lost_contact']}。".replace("None", "无记录"))
            lines.append("| {seat} | {peak} | {peak_waiting} | {fired} | {waves} | {firing_waves} | {lost_contact} | {stalled} |".format(**s).replace("None", "—"))
        lines += ["", "| 席位 | 交付数量 | 交付后开火人数 | 平均首次开火用时（秒） | 最后推进刻 | 最后击伤建筑刻 | 最后交付刻 |",
                  "|---|---:|---:|---:|---:|---:|---:|"]
        for s in result["seats"]:
            lines.append("| {seat} | {delivered} | {joined} | {mean_to_fire_seconds} | {last_progress} | {last_building_hit} | {last_delivery} |".format(**s).replace("None", "—"))
        lines.append("")
        for s in result["seats"]:
            if s["faction"] != "Atlas":
                continue
            names = {"113": "T1 地面侦察车（113）", "107": "采矿机（107）", "108": "通用母厂（108）"}
            losses = [f"第 {t} 刻损失{names[u]}" for u, t in s["first_loss"].items() if u in names]
            if losses:
                lines += [f"席位 {s['seat']} 各类型首次战损依次为" + "，".join(losses) + "。", ""]
    if change:
        print("首次采样差异", change["baseline"]["tick"], "刻，席位", change["baseline"]["seat"])
        lines.append(f"每 300 刻对齐一次。第 {change['baseline']['tick']} 刻，席位 {change['baseline']['seat']} 首次出现采样差异。")
    lines += ["", "峰值按每 300 刻与末刻的快照统计。机动战力包含侦察单位。出击按下令计，实际位移、接近目标格、开火与伤害见同目录 comparison.json。最后击伤建筑及逐轮伤害仅统计弹体，累计伤害取全局账本。"]
    with (folder / "summary.md").open("x", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
    print("对局诊断只供排查，未决不计为验收通过。")
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path, help="已验收版本的事件文件")
    parser.add_argument("candidate", type=Path, help="相同配置的待测事件文件")
    parser.add_argument("--out", required=True, type=Path, help="新的报告目录")
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    compare(args.out, [args.baseline, args.candidate])
