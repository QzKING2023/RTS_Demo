"""离线宏观多样性与对称性体检脚本。

读取无头批量对局账本（BatchMatchLedger JSON，含 Macro 字段），生成面向 Transformer 训练防过拟合的
宏观多样性、动作覆盖率、对称性消融与异常分桶报告。零外部依赖，可直接对单份或对照目录运行。
"""
import argparse
from collections import Counter
import json
import math
from pathlib import Path
import sys


ARCHETYPE_NAMES = {
    0: "Seeded",
    1: "Standard",
    2: "Aggro",
    3: "Defense",
    4: "Tech",
}

SECONDARY_DOMAIN_NAMES = {
    0: "LandOnly",
    1: "AirPreferred",
    2: "NavalIfPossible",
}

CORE_FORM_NAMES = {
    0: "Ordinary",
    1: "Fortress",
    2: "Radar",
}


def percentile(values, ratio):
    if not values:
        return 0.0
    ordered = sorted(values)
    if len(ordered) == 1:
        return float(ordered[0])
    pos = (len(ordered) - 1) * ratio
    lo = int(math.floor(pos))
    hi = int(math.ceil(pos))
    if lo == hi:
        return float(ordered[lo])
    return ordered[lo] + (ordered[hi] - ordered[lo]) * (pos - lo)


def load_records(path: Path):
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    records = data.get("Records")
    if not isinstance(records, list):
        raise ValueError(f"无效的批量账本格式：{path}")
    return records


def seat_macro(seat):
    return seat.get("Macro") or {}


def match_signature(record):
    """提取决定一局宏观轨迹是否坍缩为重复模板的紧凑指纹。"""
    seat_parts = []
    for seat in sorted(record.get("Seats", []), key=lambda s: s.get("SeatIndex", 0)):
        m = seat_macro(seat)
        seat_parts.append((
            seat.get("SeatIndex", 0),
            m.get("FirstThreeMinesHash", 0),
            m.get("FirstFourOrdersHash", 0),
            m.get("FirstSearchGoalHash", 0),
            m.get("FirstDamageTick", 0),
            m.get("FirstDamageQuadrant", -1),
            m.get("SecondFactoryTick", 0),
            m.get("FirstAirModuleTick", 0),
            m.get("FirstNavalModuleTick", 0),
            m.get("FirstTier2Tick", 0),
            seat.get("UnitsBuilt", 0),
            seat.get("UnitsLost", 0),
        ))
    return (
        record.get("WinningTeam", -1),
        record.get("DurationTicks", 0),
        bool(record.get("TimedOut", False)),
        tuple(seat_parts),
    )


def match_feature_vector(record):
    """构造用于衡量不同种子间宏观差异幅度的数值向量。"""
    seats = sorted(record.get("Seats", []), key=lambda s: s.get("SeatIndex", 0))
    vec = [
        float(record.get("DurationSeconds", 0.0)),
        float(record.get("WinningTeam", -1)),
    ]
    for seat in seats:
        m = seat_macro(seat)
        vec.extend([
            float(m.get("FirstMineTick", 0)) / 30.0,
            float(m.get("SecondMineTick", 0)) / 30.0,
            float(m.get("FirstFactoryTick", 0)) / 30.0,
            float(m.get("SecondFactoryTick", 0)) / 30.0,
            float(m.get("FirstTier2Tick", 0)) / 30.0,
            float(m.get("FirstAirModuleTick", 0)) / 30.0,
            float(m.get("FirstNavalModuleTick", 0)) / 30.0,
            float(m.get("FirstDamageTick", 0)) / 30.0,
            float(m.get("FirstDamageQuadrant", -1)),
            float(m.get("LandBuilt", 0)),
            float(m.get("AirBuilt", 0)),
            float(m.get("NavalMobileBuilt", m.get("SeaSurfaceBuilt", 0)) + m.get("SubmergedBuilt", 0)),
            float(m.get("MaxFactories", 0)),
            float(m.get("ExtractorT2Upgrades", 0)),
            float(m.get("Tier2Built", 0)),
            float(m.get("Tier3Built", 0)),
            float(m.get("DefenseBuilt", 0)),
            float(m.get("MassAcquiredAt180s", 0.0)),
            float(m.get("UnitsLostAt180s", 0)),
            float(seat.get("UnitsBuilt", 0)),
            float(seat.get("TotalMassAcquired", 0.0)),
        ])
    return vec


def pairwise_normalized_distances(records):
    if len(records) < 2:
        return {"pairs": 0, "p10": 0.0, "p50": 0.0, "p90": 0.0, "min": 0.0}
    vectors = [match_feature_vector(r) for r in records]
    dims = len(vectors[0])
    scales = []
    for d in range(dims):
        col = [v[d] for v in vectors]
        span = max(col) - min(col)
        scales.append(span if span > 1e-6 else 1.0)

    distances = []
    for i in range(len(vectors)):
        for j in range(i + 1, len(vectors)):
            sq = 0.0
            for d in range(dims):
                diff = (vectors[i][d] - vectors[j][d]) / scales[d]
                sq += diff * diff
            distances.append(math.sqrt(sq / dims))
    return {
        "pairs": len(distances),
        "min": round(min(distances), 4),
        "p10": round(percentile(distances, 0.10), 4),
        "p50": round(percentile(distances, 0.50), 4),
        "p90": round(percentile(distances, 0.90), 4),
    }


def analyze_group(name, records):
    total = len(records)
    timed_out = [r for r in records if r.get("TimedOut") or r.get("WinningTeam", -1) not in (0, 1)]
    finished = [r for r in records if r not in timed_out]
    alpha_wins = sum(1 for r in finished if r.get("WinningTeam") == 0)
    bravo_wins = sum(1 for r in finished if r.get("WinningTeam") == 1)
    durations = [float(r.get("DurationSeconds", 0.0)) for r in finished]

    sig_counter = Counter(match_signature(r) for r in records)
    unique_trajectories = len(sig_counter)
    duplicate_clusters = sorted((c for c in sig_counter.values() if c > 1), reverse=True)

    seats_all = [seat for r in records for seat in r.get("Seats", [])]
    seat_count = len(seats_all)
    mine_hashes = Counter()
    order_hashes = Counter()
    search_hashes = Counter()
    quadrants = Counter()
    archetypes = Counter()
    secondary_domains = Counter()

    coverage_counts = Counter()
    artillery_built = 0
    artillery_deployed = 0
    artillery_fired = 0
    artillery_outliers = []
    artillery_unsettled_outliers = []
    stalled_seats = []
    zero_damage_seats = []
    high_mass_low_capacity_seats = []
    multi_factory_tier_stall_seats = []
    zero_reclaim_combat_seats = []
    module_thrash_seats = []
    max_factories_list = []
    engineers_lost_list = []
    mass_reclaimed_list = []
    assisted_orders_list = []
    factory_upgrade_assisted_list = []
    total_short_flips = 0

    for r in records:
        seed = r.get("LaunchSeed", 0)
        for seat in r.get("Seats", []):
            m = seat_macro(seat)
            s_idx = seat.get("SeatIndex", 0)
            mine_hashes[m.get("FirstThreeMinesHash", 0)] += 1
            order_hashes[m.get("FirstFourOrdersHash", 0)] += 1
            search_hashes[m.get("FirstSearchGoalHash", 0)] += 1
            if m.get("FirstDamageQuadrant", -1) >= 0:
                quadrants[m.get("FirstDamageQuadrant")] += 1
            archetypes[ARCHETYPE_NAMES.get(m.get("Archetype", 0), str(m.get("Archetype", 0)))] += 1
            secondary_domains[SECONDARY_DOMAIN_NAMES.get(m.get("SecondaryDomain", 0), str(m.get("SecondaryDomain", 0)))] += 1

            if m.get("SecondFactoryTick", 0) > 0:
                coverage_counts["第二座通用母厂"] += 1
            if m.get("MaxFactories", 0) >= 3:
                coverage_counts["三座及以上通用母厂"] += 1
            if m.get("FirstAirModuleTick", 0) > 0 or m.get("AirBuilt", 0) > 0:
                coverage_counts["空军产线/空军单位"] += 1
            if m.get("FirstNavalModuleTick", 0) > 0 or m.get("NavalMobileBuilt", 0) > 0 or m.get("SubmergedBuilt", 0) > 0:
                coverage_counts["海军产线/舰艇单位"] += 1
            if m.get("RetoolCount", 0) > 0:
                coverage_counts["挂件切换/转产"] += 1
            if m.get("AssistedOrders", 0) > 0 or m.get("FactoryUpgradeAssisted", 0) > 0:
                coverage_counts["多工程兵协同协助"] += 1
            if float(seat.get("TotalMassReclaimed", 0.0)) > 0.0 or m.get("FirstReclaimTick", 0) > 0:
                coverage_counts["战地残骸回收"] += 1
            if m.get("ExtractorT2Upgrades", 0) > 0:
                coverage_counts["提取器 T2 升级"] += 1
            if m.get("ExtractorT3Upgrades", 0) > 0:
                coverage_counts["提取器 T3 升级"] += 1
            if m.get("FirstTier2StartTick", 0) > 0 or m.get("FirstTier2Tick", 0) > 0:
                coverage_counts["T2 母厂升阶启动"] += 1
            if m.get("FirstTier2Tick", 0) > 0 or m.get("Tier2Built", 0) > 0:
                coverage_counts["T2 科技升阶"] += 1
            if m.get("FirstTier3StartTick", 0) > 0 or m.get("FirstTier3Tick", 0) > 0:
                coverage_counts["T3 母厂升阶启动"] += 1
            if m.get("FirstTier3Tick", 0) > 0 or m.get("Tier3Built", 0) > 0:
                coverage_counts["T3 科技升阶"] += 1
            if m.get("CoreSpecForm", 0) == 1:
                coverage_counts["核心专精：行星要塞"] += 1
            if m.get("CoreSpecForm", 0) == 2:
                coverage_counts["核心专精：核心雷达"] += 1
            if m.get("DefenseBuilt", 0) > 0:
                coverage_counts["防御设施建造"] += 1
            if m.get("LongRangeArtilleryBuilt", 0) > 0 or m.get("FirstLongRangeArtilleryTick", 0) > 0:
                coverage_counts["长程火炮建造（160/161）"] += 1
            if m.get("ShieldBuilt", 0) > 0:
                coverage_counts["区域护盾建造"] += 1
            if m.get("Tier3ShieldBuilt", 0) > 0:
                coverage_counts["T3 区域护盾建造（167）"] += 1
            if m.get("FirstColossusTick", 0) > 0 or m.get("ExperimentalBuilt", 0) > 0:
                coverage_counts["实验级巨像"] += 1

            built_a = int(m.get("SettleArtilleryBuilt", 0))
            deployed_a = int(m.get("SettleArtilleryDeployed", 0))
            fired_a = int(m.get("SettleArtilleryFired", 0))
            artillery_built += built_a
            artillery_deployed += deployed_a
            artillery_fired += fired_a
            if built_a >= 3 and fired_a / built_a < 0.30:
                artillery_outliers.append(f"种子 {seed} 席位 {s_idx}（{fired_a}/{built_a}）")
            if built_a >= 3 and deployed_a / built_a < 0.50:
                artillery_unsettled_outliers.append(f"种子 {seed} 席位 {s_idx}（{deployed_a}/{built_a}）")
            if seat.get("UnitsBuilt", 0) < 3:
                stalled_seats.append(f"种子 {seed} 席位 {s_idx}（交付 {seat.get('UnitsBuilt', 0)}）")
            if float(seat.get("TotalDamageDealt", 0.0)) <= 0.0:
                zero_damage_seats.append(f"种子 {seed} 席位 {s_idx}")
            max_fac = int(m.get("MaxFactories", 0))
            eng_lost = int(m.get("EngineersLost", 0))
            short_flips = int(m.get("ShortModuleFlips", 0))
            total_mass = float(seat.get("TotalMassAcquired", 0.0))
            reclaimed_mass = float(seat.get("TotalMassReclaimed", 0.0))
            units_lost = int(seat.get("UnitsLost", 0))
            max_factories_list.append(max_fac)
            engineers_lost_list.append(eng_lost)
            mass_reclaimed_list.append(reclaimed_mass)
            assisted_orders_list.append(int(m.get("AssistedOrders", 0)))
            factory_upgrade_assisted_list.append(int(m.get("FactoryUpgradeAssisted", 0)))
            total_short_flips += short_flips
            if (
                total_mass >= 25000.0
                and max_fac <= 1
                and m.get("FirstTier2Tick", 0) == 0
                and m.get("SecondFactoryTick", 0) == 0
            ):
                high_mass_low_capacity_seats.append(
                    f"种子 {seed} 席位 {s_idx}（总物质 {int(total_mass)}，峰值母厂 {max_fac}）"
                )
            if (
                total_mass >= 20000.0
                and max_fac >= 2
                and m.get("FirstTier2StartTick", 0) == 0
                and m.get("FirstTier2Tick", 0) == 0
            ):
                multi_factory_tier_stall_seats.append(
                    f"种子 {seed} 席位 {s_idx}（总物质 {int(total_mass)}，峰值母厂 {max_fac}）"
                )
            if units_lost >= 15 and reclaimed_mass <= 0.0 and m.get("FirstReclaimTick", 0) == 0:
                zero_reclaim_combat_seats.append(f"种子 {seed} 席位 {s_idx}（阵亡 {units_lost}，回收 0）")
            if short_flips >= 3:
                module_thrash_seats.append(f"种子 {seed} 席位 {s_idx}（短时切换 {short_flips} 次）")

    # 估计开局前 90 秒分叉：按席位看 (前3矿哈希, 前4单哈希, 首搜索目标哈希) 组合的唯一比例
    opening_combos = Counter()
    for r in records:
        combo = tuple(
            (
                seat.get("SeatIndex", 0),
                seat_macro(seat).get("FirstThreeMinesHash", 0),
                seat_macro(seat).get("FirstFourOrdersHash", 0),
                seat_macro(seat).get("FirstSearchGoalHash", 0),
            )
            for seat in sorted(r.get("Seats", []), key=lambda s: s.get("SeatIndex", 0))
        )
        opening_combos[combo] += 1

    coverage = {}
    ordered_keys = [
        "第二座通用母厂",
        "三座及以上通用母厂",
        "空军产线/空军单位",
        "海军产线/舰艇单位",
        "挂件切换/转产",
        "多工程兵协同协助",
        "战地残骸回收",
        "提取器 T2 升级",
        "提取器 T3 升级",
        "T2 母厂升阶启动",
        "T2 科技升阶",
        "T3 母厂升阶启动",
        "T3 科技升阶",
        "核心专精：行星要塞",
        "核心专精：核心雷达",
        "防御设施建造",
        "长程火炮建造（160/161）",
        "区域护盾建造",
        "T3 区域护盾建造（167）",
        "实验级巨像",
    ]
    for key in ordered_keys:
        cnt = coverage_counts[key]
        coverage[key] = {
            "seats": cnt,
            "total_seats": seat_count,
            "rate": round(cnt / seat_count, 4) if seat_count else 0.0,
        }

    return {
        "name": name,
        "matches": total,
        "finished": len(finished),
        "timed_out": len(timed_out),
        "timed_out_seeds": [r.get("LaunchSeed", 0) for r in timed_out],
        "finish_rate": round(len(finished) / total, 4) if total else 0.0,
        "alpha_wins": alpha_wins,
        "bravo_wins": bravo_wins,
        "alpha_win_rate": round(alpha_wins / len(finished), 4) if finished else 0.0,
        "duration_seconds": {
            "min": round(min(durations), 1) if durations else 0.0,
            "p50": round(percentile(durations, 0.50), 1) if durations else 0.0,
            "max": round(max(durations), 1) if durations else 0.0,
        },
        "unique_trajectories": unique_trajectories,
        "unique_trajectory_rate": round(unique_trajectories / total, 4) if total else 0.0,
        "duplicate_clusters": duplicate_clusters,
        "unique_openings": len(opening_combos),
        "opening_unique_rate": round(len(opening_combos) / total, 4) if total else 0.0,
        "distinct_opening_hashes": {
            "mine_orders": len(mine_hashes),
            "production_openings": len(order_hashes),
            "search_goals": len(search_hashes),
            "first_damage_quadrants": len(quadrants),
        },
        "pairwise_distance": pairwise_normalized_distances(records),
        "archetypes": dict(archetypes),
        "secondary_domains": dict(secondary_domains),
        "coverage": coverage,
        "artillery_sentinel": {
            "built": artillery_built,
            "deployed": artillery_deployed,
            "settle_rate": round(artillery_deployed / artillery_built, 4) if artillery_built else None,
            "fired": artillery_fired,
            "fire_rate": round(artillery_fired / artillery_built, 4) if artillery_built else None,
            "outliers": artillery_outliers,
            "unsettled_outliers": artillery_unsettled_outliers,
        },
        "macro_health": {
            "avg_max_factories": round(sum(max_factories_list) / seat_count, 2) if seat_count else 0.0,
            "avg_engineers_lost": round(sum(engineers_lost_list) / seat_count, 2) if seat_count else 0.0,
            "total_short_module_flips": total_short_flips,
            "avg_mass_reclaimed": round(sum(mass_reclaimed_list) / seat_count, 1) if seat_count else 0.0,
            "avg_assisted_orders": round(sum(assisted_orders_list) / seat_count, 2) if seat_count else 0.0,
            "avg_factory_upgrade_assisted": round(sum(factory_upgrade_assisted_list) / seat_count, 2) if seat_count else 0.0,
        },
        "anomalies": {
            "timed_out_seeds": [r.get("LaunchSeed", 0) for r in timed_out],
            "stalled_seats": stalled_seats,
            "zero_damage_seats": zero_damage_seats,
            "high_mass_low_capacity_seats": high_mass_low_capacity_seats,
            "multi_factory_tier_stall_seats": multi_factory_tier_stall_seats,
            "zero_reclaim_combat_seats": zero_reclaim_combat_seats,
            "unsettled_artillery_seats": artillery_unsettled_outliers,
            "module_thrash_seats": module_thrash_seats,
        },
    }


SWAP_CASES = {
    "AggroTech": "跨风格", "TechAggro": "跨风格",
    "Standard": "标准档镜像", "Aggro": "进攻档镜像",
    "Seeded": "五轴配置", "SeededSwap": "五轴配置",
    "ReverseSpawn": "标准档交换出生点",
}


def analyze_symmetry(records, cases=None):
    if not records:
        return None
    if cases is not None and len(cases) != len(records):
        raise ValueError("换位标签数与场次数不一致")
    fixed = {("Aggro", "Tech"): "AggroTech", ("Tech", "Aggro"): "TechAggro",
             ("Standard", "Standard"): "Standard", ("Aggro", "Aggro"): "Aggro"}
    by_seed = {}
    rows = []
    for index, rec in enumerate(records):
        seed = rec["LaunchSeed"]
        sample = by_seed.setdefault(seed, {})
        teams = sorted(rec["Seats"], key=lambda seat: seat["TeamIndex"])
        macros = [seat_macro(s) for s in teams]
        profiles = [ARCHETYPE_NAMES[m["Archetype"]] for m in macros]
        # 旧账本只有固定档，依据双方实际原型配对。
        inferred = fixed.get(tuple(profiles))
        case = inferred if cases is None else cases[index]
        if case not in SWAP_CASES or case in sample:
            raise ValueError(f"种子 {seed} 的换位标签无效或重复 {case}")
        if case not in ("Seeded", "SeededSwap") and inferred != ("Standard" if case == "ReverseSpawn" else case):
            raise ValueError(f"种子 {seed} 的固定档与标签 {case} 不一致")
        seats = [seat.get("SeatIndex", seat["TeamIndex"] * 4) for seat in teams]
        if ([s["TeamIndex"] for s in teams] != [0, 1] or
                seats != ([4, 0] if case == "ReverseSpawn" else [0, 4]) or
                any(s.get("SpawnSide", i) != i for i, s in enumerate(teams))):
            raise ValueError(f"种子 {seed} 的席位或出生点不符合对照设计")
        if case in ("Seeded", "SeededSwap"):
            sources = [4, 0] if case == "SeededSwap" else [0, 4]
            profiles = [f"原席位{source}（{name}）" for source, name in zip(sources, profiles)]
        timed_out = bool(rec.get("TimedOut"))
        winner = -1 if timed_out else rec.get("WinningTeam", -1)
        if winner not in (-1, 0, 1):
            raise ValueError(f"种子 {seed} 的胜方无效")
        deltas = []
        for field in ("FirstMineTick", "FirstFactoryTick", "FirstDamageTick"):
            a, b = (m.get(field, 0) for m in macros)
            deltas.append(a - b if a and b else None)
        item = dict(seed=seed, case=case, alpha_seat=seats[0], bravo_seat=seats[1],
                    alpha_profile=profiles[0], bravo_profile=profiles[1], winner_team=winner,
                    winner_seat=seats[winner] if winner >= 0 else -1,
                    winner_profile=profiles[winner] if winner >= 0 else "Unresolved",
                    duration_seconds=round(rec.get("DurationSeconds", 0), 1),
                    timed_out=timed_out, delta_ticks=deltas)
        sample[case] = item
        rows.append(item)

    def wins(items):
        return dict(matches=len(items), finished=sum(r["winner_team"] >= 0 for r in items),
                    seat0=sum(r["winner_seat"] == 0 for r in items),
                    alpha=sum(r["winner_team"] == 0 for r in items))

    totals = {"全部": wins(rows)}
    for label in dict.fromkeys(SWAP_CASES.values()):
        group = [r for r in rows if SWAP_CASES[r["case"]] == label]
        if group:
            totals[label] = wins(group)

    pairs = {}
    for left, right in (("AggroTech", "TechAggro"), ("Seeded", "SeededSwap"), ("Standard", "ReverseSpawn")):
        counts = Counter(dict.fromkeys(("complete", "excluded", "seat", "seat0", "seat4",
                                        "style", "left", "right", "spawn", "alpha", "bravo"), 0))
        for seed, sample in by_seed.items():
            a, b = sample.get(left), sample.get(right)
            if not a and not b:
                continue
            if not a or not b or min(a["winner_team"], b["winner_team"]) < 0:
                counts["excluded"] += 1
                continue
            if (a["alpha_profile"], a["bravo_profile"]) != (b["bravo_profile"], b["alpha_profile"]):
                raise ValueError(f"种子 {seed} 的 {left} 与 {right} 未互换配置")
            counts["complete"] += 1
            if a["winner_seat"] == b["winner_seat"]:
                counts["seat"] += 1
                counts["seat0" if a["winner_seat"] == 0 else "seat4"] += 1
            elif right == "ReverseSpawn":
                counts["spawn"] += 1
                counts["alpha" if a["winner_team"] == 0 else "bravo"] += 1
            else:
                counts["style"] += 1
                counts["left" if a["winner_team"] == 0 else "right"] += 1
        if counts["complete"] or counts["excluded"]:
            pairs[SWAP_CASES[right]] = counts

    styles = pairs.get("跨风格", Counter()) + pairs.get("五轴配置", Counter())
    spawn = pairs.get("标准档交换出生点", Counter())
    if not styles["complete"]:
        verdict = "没有完整决胜的风格换位配对，无法归因。"
    elif styles["style"] == styles["complete"]:
        verdict = "风格主导。所有完整风格配对的胜方都随配置换位。"
    elif max(styles["seat0"], styles["seat4"]) == styles["complete"]:
        seat = 0 if styles["seat0"] else 4
        verdict = f"完整风格配对均由席位 {seat} 连胜，提示出生位或席位序偏置。"
    else:
        verdict = "结果混合。完整风格配对未一致指向同一席位或风格主导。"
    if spawn["complete"]:
        if max(spawn["seat0"], spawn["seat4"]) == spawn["complete"]:
            verdict += "标准档交换出生点后，胜方始终跟随同一席位，优先排查席位序与实体编号。"
        elif max(spawn["alpha"], spawn["bravo"]) == spawn["complete"]:
            verdict += "标准档交换出生点后，胜方始终跟随同一出生点及队伍，优先排查空间方向与队伍规则。"
        else:
            verdict += "标准档交换出生点的结果混合。"
    else:
        verdict += "缺少完整的出生点对照，无法区分席位序与出生点。"
    return dict(pair=rows, totals=totals, pairs=pairs, verdict=verdict)


def symmetry_markdown(sym):
    def rate(k, n):
        return f"{k}/{n}（{k/n:.1%}）" if n else "—"

    lines = ["## 配对换位对称性消融", "", sym["verdict"], "",
             "固定档可能重复同一轨迹。比例只描述本批样本，不能当作独立试验的因果贡献。", "",
             "### 席位与出生点胜率", "",
             "| 对照 | 未决 | 席位 0 | 席位 4 | 甲队西岸 | 乙队东岸 |",
             "| --- | ---: | ---: | ---: | ---: | ---: |"]
    for name, g in sym["totals"].items():
        n, a, s = g["finished"], g["alpha"], g["seat0"]
        lines.append(f"| {name} | {g['matches']-n} | {rate(s,n)} | {rate(n-s,n)} | {rate(a,n)} | {rate(n-a,n)} |")
    lines += ["", "### 同一种子两局的胜方归属", "",
              "仅计两局均决胜的配对。五轴配置按抽取它的原席位区分，即使原型相同也分别统计。", "",
              "| 对照 | 未完整决胜 | 席位主导 | 风格主导 | 出生点主导 | 跟随风格或出生点的配对数 |",
              "| --- | ---: | ---: | ---: | ---: | --- |"]
    for name, g in sym["pairs"].items():
        n = g["complete"]
        reverse = name == "标准档交换出生点"
        style = "—" if reverse else rate(g["style"], n)
        spawn = rate(g["spawn"], n) if reverse else "—"
        if reverse:
            detail = f"甲队 {g['alpha']}，乙队 {g['bravo']}"
        else:
            a, b = ("Aggro", "Tech") if name == "跨风格" else ("原席位 0", "原席位 4")
            detail = f"{a} {g['left']}，{b} {g['right']}"
        lines.append(f"| {name} | {g['excluded']} | {rate(g['seat'],n)} | {style} | {spawn} | {detail} |")
    lines += ["", "### 各种子的对局明细", "",
              "时间差按甲队减乙队计算，单位为模拟刻（每秒 30 刻）。负数表示甲队更早，缺少事件记为 —。"
              "首矿按首笔有效采矿建筑订单计，首厂按首座通用母厂完工计，首交火按首次造成伤害计。", "",
              "| 种子 | 对照 | 甲队（席位） | 乙队（席位） | 胜方 | 胜方风格 | 时长（秒） | 首矿差 | 首厂差 | 首交火差 |",
              "| ---: | --- | --- | --- | --- | --- | ---: | ---: | ---: | ---: |"]
    for r in sorted(sym["pair"], key=lambda row: row["seed"]):
        winner = "超时" if r["timed_out"] else {0: "甲队", 1: "乙队", -1: "未决"}[r["winner_team"]]
        profile = r["winner_profile"] if r["winner_team"] >= 0 else "—"
        delta = " | ".join(str(v) if v is not None else "—" for v in r["delta_ticks"])
        lines.append(f"| {r['seed']} | {SWAP_CASES[r['case']]} | {r['alpha_profile']}（{r['alpha_seat']}） | "
                     f"{r['bravo_profile']}（{r['bravo_seat']}） | {winner} | {profile} | {r['duration_seconds']} | {delta} |")
    return lines + [""]


def read_symmetry(path):
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    return analyze_symmetry(data["Records"], data.get("Cases"))


def render_markdown(summary):
    lines = ["# 阿特拉斯基准 AI 宏观多样性与对称性体检报告", ""]
    groups = summary["groups"]
    if len(groups) >= 2:
        lines.append("## 1. 改前基线与种子化改造核心对照")
        lines.append("")
        lines.append("| 指标 | " + " | ".join(g["name"] for g in groups) + " |")
        lines.append("| --- | " + " | ".join("---:" for _ in groups) + " |")

        def row(label, fn):
            lines.append("| " + label + " | " + " | ".join(str(fn(g)) for g in groups) + " |")

        row("对局总数", lambda g: g["matches"])
        row("自然完赛率", lambda g: f"{g['finished']}/{g['matches']} ({g['finish_rate']*100:.1f}%)")
        row("唯一轨迹比例", lambda g: f"{g['unique_trajectories']}/{g['matches']} ({g['unique_trajectory_rate']*100:.1f}%)")
        row("唯一开局比例（矿/产/搜）", lambda g: f"{g['unique_openings']}/{g['matches']} ({g['opening_unique_rate']*100:.1f}%)")
        row("两两宏观距离中位数（P50）", lambda g: f"{g['pairwise_distance']['p50']:.4f}")
        row("甲队胜率（仅计完赛局）", lambda g: f"{g['alpha_wins']}/{g['finished']} ({g['alpha_win_rate']*100:.1f}%)")
        row("决胜时长（最短 / 中位 / 最长秒）", lambda g: f"{g['duration_seconds']['min']} / {g['duration_seconds']['p50']} / {g['duration_seconds']['max']}")
        row("需停稳火炮类单位停稳部署率", lambda g: (
            "无样本" if g["artillery_sentinel"].get("settle_rate") is None
            else f"{g['artillery_sentinel'].get('deployed', 0)}/{g['artillery_sentinel']['built']} ({g['artillery_sentinel']['settle_rate']*100:.1f}%)"
        ))
        row("需停稳火炮类单位开火率", lambda g: (
            "无样本" if g["artillery_sentinel"]["fire_rate"] is None
            else f"{g['artillery_sentinel']['fired']}/{g['artillery_sentinel']['built']} ({g['artillery_sentinel']['fire_rate']*100:.1f}%)"
        ))
        row("席均残骸回收物质", lambda g: f"{g.get('macro_health', {}).get('avg_mass_reclaimed', 0.0):.1f}")
        row("席均多工程兵协同工单（含升阶协助）", lambda g: (
            f"{g.get('macro_health', {}).get('avg_assisted_orders', 0.0):.2f} "
            f"({g.get('macro_health', {}).get('avg_factory_upgrade_assisted', 0.0):.2f})"
        ))
        lines.append("")

    for idx, g in enumerate(groups, start=2):
        lines.append(f"## {idx}. 分组详情：{g['name']}")
        lines.append("")
        d = g["distinct_opening_hashes"]
        lines.append(
            f"- **轨迹与开局分化**：{g['unique_trajectories']}/{g['matches']} 条唯一轨迹"
            f"（重复簇：{g['duplicate_clusters'] or '无'}）；不同扩矿序 {d['mine_orders']} 种、"
            f"不同首轮生产序 {d['production_openings']} 种、不同首搜索目标 {d['search_goals']} 种、"
            f"首次交火象限覆盖 {d['first_damage_quadrants']} 个。"
        )
        lines.append(
            f"- **风格与跨域分布**：原型分布 `{g['archetypes']}`，副挂件倾向 `{g['secondary_domains']}`。"
        )
        art = g["artillery_sentinel"]
        settle_text = "无样本" if art.get("settle_rate") is None else f"{art.get('deployed', 0)}/{art['built']}（{art['settle_rate']*100:.1f}%）"
        rate_text = "无样本" if art["fire_rate"] is None else f"{art['fired']}/{art['built']}（{art['fire_rate']*100:.1f}%）"
        unsettled = art.get("unsettled_outliers", [])
        lines.append(
            f"- **需停稳火炮类单位监控列**：停稳部署率 {settle_text}，全局开火率 {rate_text}"
            f"；未停稳离群席位：{', '.join(unsettled) if unsettled else '无'}"
            f"；低开火率离群席位：{', '.join(art['outliers']) if art['outliers'] else '无'}。"
        )
        health = g.get("macro_health", {})
        lines.append(
            f"- **产能与运转健康度**：席均峰值通用母厂 {health.get('avg_max_factories', 0.0):.2f} 座、"
            f"席均阵亡工程兵 {health.get('avg_engineers_lost', 0.0):.2f} 名、"
            f"席均残骸回收物质 {health.get('avg_mass_reclaimed', 0.0):.1f}、"
            f"席均多工程兵协同工单 {health.get('avg_assisted_orders', 0.0):.2f} 项"
            f"（其中母厂升阶协助 {health.get('avg_factory_upgrade_assisted', 0.0):.2f} 项）、"
            f"5 秒内短时挂件震荡累计 {health.get('total_short_module_flips', 0)} 次。"
        )
        lines.append("")
        lines.append("### Transformer 宏观动作与阵营特色覆盖率")
        lines.append("")
        lines.append("| 宏观动作或特色机制 | 触发席位数 | 触发覆盖率 | 训练采样提示 |")
        lines.append("| --- | ---: | ---: | --- |")
        for key, item in g["coverage"].items():
            rate = item["rate"]
            note = "零覆盖（需检查触发条件或补充示范）" if rate == 0 else "偏低（<10%，模仿学习可按需补样）" if rate < 0.10 else "正常覆盖"
            lines.append(f"| {key} | {item['seats']}/{item['total_seats']} | {rate*100:.1f}% | {note} |")
        lines.append("")

        anom = g["anomalies"]
        lines.append("### 异常分桶（仅异常桶触发下钻）")
        lines.append("")
        lines.append(f"- 超时未决种子：{anom['timed_out_seeds'] or '无'}")
        lines.append(f"- 疑似停产席位（整局交付 < 3）：{anom['stalled_seats'] or '无'}")
        lines.append(f"- 全程零伤害席位：{anom['zero_damage_seats'] or '无'}")
        lines.append(f"- 高经济低产能异常（总物质 ≥ 25000 却卡单座 T1 厂）：{anom.get('high_mass_low_capacity_seats') or '无'}")
        lines.append(f"- 多座母厂未升阶异常（总物质 ≥ 20000 且峰值母厂 ≥ 2 却未启动 T2 升阶）：{anom.get('multi_factory_tier_stall_seats') or '无'}")
        lines.append(f"- 激战零回收异常（阵亡 ≥ 15 且全程零残骸回收）：{anom.get('zero_reclaim_combat_seats') or '无'}")
        lines.append(f"- 需停稳火炮未部署异常（建造 ≥ 3 且停稳部署率 < 50%）：{anom.get('unsettled_artillery_seats') or '无'}")
        lines.append(f"- 挂件短时震荡异常（5 秒内反切 ≥ 3 次）：{anom.get('module_thrash_seats') or '无'}")
        lines.append("")

    sym = summary.get("symmetry")
    if sym:
        lines.extend(symmetry_markdown(sym))

    det = summary.get("determinism")
    if det is not None:
        lines.append("## 同种子确定性复核")
        lines.append("")
        lines.append(
            f"- 种子 `{det.get('seed')}` 重复运行 `{det.get('ticks')}` 刻："
            f"**{'通过（逐刻零漂移）' if det.get('passed') else '失败'}**"
            + (f"（首次差异刻：{det.get('first_diff_tick')}）" if det.get("first_diff_tick") is not None else "")
        )
        lines.append("")

    return "\n".join(lines)


def generate_report(folder: Path):
    groups = []
    for filename, label in (
        ("baseline.json", "固定标准档基线（Standard）"),
        ("seeded.json", "五轴种子化风格档（Seeded）"),
    ):
        path = folder / filename
        if path.is_file():
            groups.append(analyze_group(label, load_records(path)))
    if not groups:
        for path in sorted(folder.glob("*.json")):
            if path.name in ("run.json", "symmetry.json", "determinism.json", "diversity-summary.json"):
                continue
            groups.append(analyze_group(path.stem, load_records(path)))

    symmetry = None
    sym_path = folder / "symmetry.json"
    if sym_path.is_file():
        symmetry = read_symmetry(sym_path)
    if not groups and not symmetry:
        raise ValueError(f"目录下未找到可分析的批量账本 JSON：{folder}")

    determinism = None
    det_path = folder / "determinism.json"
    if det_path.is_file():
        determinism = json.loads(det_path.read_text(encoding="utf-8-sig"))

    summary = {"groups": groups, "symmetry": symmetry, "determinism": determinism}
    (folder / "diversity-summary.json").write_text(
        json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    report_md = render_markdown(summary)
    (folder / "diversity-report.md").write_text(report_md, encoding="utf-8")
    return summary


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path, help="包含批量账本 JSON 的目录，或单个账本 JSON 文件")
    parser.add_argument("--out", type=Path, help="指定输出目录（输入为单文件时必填）")
    args = parser.parse_args()
    target = args.folder.resolve()
    if target.is_file():
        out = (args.out or target.parent).resolve()
        out.mkdir(parents=True, exist_ok=True)
        if target.name == "symmetry.json":
            summary = {"groups": [], "symmetry": read_symmetry(target), "determinism": None}
        else:
            group = analyze_group(target.stem, load_records(target))
            summary = {"groups": [group], "symmetry": None, "determinism": None}
        (out / "diversity-summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
        (out / "diversity-report.md").write_text(render_markdown(summary), encoding="utf-8")
        print(f"已生成报告：{out / 'diversity-report.md'}")
        return 0
    summary = generate_report(target)
    print(f"已生成报告：{target / 'diversity-report.md'}（共分析 {len(summary['groups'])} 组）")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, KeyError) as exc:
        sys.exit(f"分析失败：{exc}")
