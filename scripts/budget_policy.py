"""新版父规格的登记、时间和逐项授权。授权由协调方独立保管，执行入口只读。"""
from datetime import datetime
import hashlib
import json
import re
import unicodedata

import atlas_checks as atlas
import atlas_perf as perf

TOTAL = 240 * 60
HANDOFF = 10 * 60
CLEANUP = 5


def timestamp(value):
    dt = datetime.fromisoformat(value.replace("Z", "+00:00"))
    if dt.tzinfo is None:
        raise ValueError("必须记录时区。")
    return dt.timestamp()


def finish(data):
    extra = data.get("extension")
    end = data["start"] + TOTAL
    if extra:
        minutes = extra["minutes"]
        if (type(minutes) is not int or not 1 <= minutes <= 30
                or not data["start"] <= extra["at"] < min(end, data["until"])
                or not extra["reason"].strip() or not extra["remaining"].strip()
                or extra["deadline"] != end + minutes * 60 or extra["deadline"] > data["until"]):
            raise ValueError("宽限登记无效或超过授权截止。")
        return extra["deadline"]
    return min(end, data["until"])


def extend(data, now, minutes, reason, remaining):
    if (data.get("version") != 2 or data.get("extension") or now >= finish(data)
            or any("end" not in r or r["interrupted"] for r in data["runs"])):
        raise ValueError("仅允许新版规格在到期前为收尾登记一次宽限。")
    extra = dict(at=now, minutes=minutes, reason=reason, remaining=remaining,
                 deadline=data["start"] + TOTAL + minutes * 60)
    finish(dict(data, extension=extra))
    data["extension"] = extra


def normalize(value):
    return "".join(unicodedata.normalize("NFKC", value).casefold().split())


BASELINE = "atlas-baseline-check"
BASELINE_TEST = "AtlasTrainingBaselineTests.MissingNaturalFinishes"
DEMO = "atlas-production-demo"
DEMO_TEST = "AtlasProductionDemoTests.CollectApprovedOpenings"
FIXED_AI = {BASELINE: 35, DEMO: 15, atlas.DIAGNOSTIC: 10, atlas.SEGMENTS: TOTAL // 60,
            atlas.SERIES: 75, **dict.fromkeys(perf.PARENTS, perf.MINUTES), perf.FINISH: 60}


def reject_special_focus(names):
    if any(normalize(test) in normalize(name) for name in names
           for test in (BASELINE_TEST, DEMO_TEST, *atlas.TESTS.values())):
        raise ValueError("固定对局只能通过各自的专项入口运行。")


def focus_names(args):
    pairs = [arg for arg in args if arg != "--play"]
    if (args.count("--play") > 1 or not 2 <= len(pairs) <= 20 or len(pairs) % 2
            or any(flag != "--test" for flag in pairs[::2])
            or any(not re.fullmatch(r"[A-Za-z_]\w*(?:\.\w+)+(?:\([^()\r\n]*\))?", name)
                   or name.casefold().startswith("rtsdemo.tests.") for name in pairs[1::2])):
        raise ValueError("只允许 1 至 10 个准确的测试名和可选的 --play。")
    reject_special_focus(pairs[1::2])
    return pairs[1::2]


def cases(kind, args, short, ai):
    if kind in FIXED_AI and args:
        raise ValueError(f"{kind} 不接受参数。")
    if kind == "focus":
        names = focus_names(args)
    elif kind in ai:
        from ai_checks import stages
        names = [name for _, _, group in stages(kind) for name in group] or [kind]
    else:
        names = [kind]
    if kind in short and kind != "focus" and args:
        raise ValueError("固定短测不接受参数。")
    result = sorted(normalize(name) for name in names)
    if len(set(result)) != len(result):
        raise ValueError("同一用例不能重复登记。")
    return result


def approval(folder, git, short, ai, programs):
    """只从 Git 共用目录的固定位置读清单，核对原文所在提交。"""
    path = folder.parent.parent / "rts-approvals" / folder.name / "scope.json"
    raw = path.read_bytes()
    scope = json.loads(raw)
    base = scope["base"]
    source = scope["source"]
    if (scope["parent"] != folder.name or not re.fullmatch("[0-9a-f]{40}", base)
            or not re.fullmatch("[0-9a-f]{40}", source["commit"])
            or not source["quote"].strip() or not source["dispatch"].strip()
            or source["quote"] not in git("show", source["commit"] + ":" + source["path"])):
        raise ValueError("授权原文、版本、派发依据或父规格不符。")
    git("merge-base", "--is-ancestor", source["commit"], base)
    start = timestamp(scope["since"])
    until = start + TOTAL + 1800
    if "until" in scope:
        until = min(until, timestamp(scope["until"]))
    jobs = {}
    examples = set()
    used = set()
    for item in scope["jobs"]:
        ticket, kind, args = item["ticket"], item["kind"], item["args"]
        example = normalize(item["example"])
        if (not re.fullmatch("[a-z0-9][a-z0-9-]*", ticket) or ticket in jobs
                or not example or example in examples or not isinstance(args, list)
                or not all(isinstance(arg, str) for arg in args)
                or kind not in (*short, *ai, *programs, "benchmark")):
            raise ValueError("工单、反例重复或验证入口不受支持。")
        names = cases(kind, args, short, ai)
        if kind in perf.PARENTS:
            item = dict(item, game=perf.approved_plan(folder, scope, item, git))
        elif folder.name in perf.PARENTS.values():
            raise ValueError("性能父规格只接受对应阶段的专用入口。")
        minutes, attempts = item["minutes"], item["attempts"]
        stop = min(until, timestamp(item["until"])) if "until" in item else until
        if (type(minutes) is not int or minutes <= 0 or stop <= start
                or type(attempts) is not int or attempts < 1
                or kind in short and (minutes > 5 or attempts > 2)
                or kind in programs and attempts != 1
                or kind in FIXED_AI and (minutes > FIXED_AI[kind] or attempts != 1
                                         or any(job["kind"] == kind for job in jobs.values()))):
            raise ValueError("授权次数、时长或截止无效。")
        if kind in atlas.SEQUENCES:
            atlas.validate_plan(item)
        if kind == atlas.SERIES:
            if len(scope["jobs"]) != 1:
                raise ValueError("首训八局须独立登记一张工单。")
            atlas.standard.verify_versions(item["versions"], base, git)
        if kind in short:
            if used.intersection(names):
                raise ValueError("不同工单不得复用同一短测用例。")
            used.update(names)
        jobs[ticket] = dict(item, cases=names, stop=stop, short=kind in short)
        examples.add(example)
    if not jobs or until <= start:
        raise ValueError("缺少有效工单或授权已到期。")
    return dict(version=2, parent=folder.name, start=start, until=until, jobs=jobs,
                approval=hashlib.sha256(raw).hexdigest(), source=source, base=base)


def candidate(folder, data, ticket, attempt, git):
    path = folder.parent.parent / "rts-approvals" / folder.name / f"{ticket}-{attempt}.json"
    record = json.loads(path.read_bytes())
    head = git("rev-parse", "HEAD")
    if (record["approval"] != data["approval"] or record["revision"] != head
            or record["ticket"] != ticket or record["attempt"] != attempt
            or head != data.get("revision", head) or git("status", "--porcelain")):
        raise ValueError("执行版本、授权摘要、工单次数或工作树不符。")
    git("merge-base", "--is-ancestor", data["base"], head)
    return head, record["args"]


def supplement_scope(job, prior, args, head, git):
    latest = prior[-1]
    git("merge-base", "--is-ancestor", latest["revision"], head)
    if latest["cases"] == job["cases"]:
        if args != job["args"]:
            raise ValueError("全量通过后的补验须使用原参数。")
        if git("rev-parse", latest["revision"] + "^{tree}") == git("rev-parse", head + "^{tree}"):
            raise ValueError("原用例已全部通过，提交内容未变不得补验。")
        return job["cases"]

    if (job["kind"] != "focus" or len(prior) != 2 or not prior[0]["exit"]
            or not set(latest["cases"]) < set(job["cases"])
            or ("--play" in latest["args"]) != ("--play" in job["args"])):
        raise ValueError("只有原定向短测修正后通过的复验子集可以补齐遗漏。")
    selected = focus_names(args)
    names = sorted(normalize(name) for name in selected)
    missing = set(job["cases"]) - set(latest["cases"])
    if (not set(names) <= missing or ("--play" in args) != ("--play" in job["args"])
            or selected != [name for name in focus_names(job["args"]) if name in selected]):
        raise ValueError("只能按原模式和原顺序补验复验时遗漏的用例。")
    return names


def supplement(folder, data, ticket, now, git):
    """从原工单和独立审阅凭据还原唯一一次补验，不消耗或增加原表次数。"""
    job = data["jobs"].get(ticket)
    if not job or not job["short"]:
        raise ValueError("补验仅限已登记的短测工单。")
    prior = [r for r in data["runs"] if r["ticket"] == ticket]
    if not prior or prior[-1].get("exit") != 0 or prior[-1]["interrupted"]:
        raise ValueError("原工单必须已有成功结束的最近一次运行。")
    path = folder.parent.parent / "rts-approvals" / folder.name / f"{ticket}-supplement.json"
    raw = path.read_bytes()
    permit = json.loads(raw)
    roles = [normalize(permit[key]) for key in ("coordinator", "reviewer", "implementer")]
    if (not all(roles) or len(set(roles)) != 3 or not permit["evidence"].strip()
            or not permit["dispatch"].strip() or not permit["finding"].strip()
            or permit["reason"] not in ("漏测", "夹具遗漏", "覆盖不足")):
        raise ValueError("须由协调者依据独立审阅证据逐项批准同范围补验。")
    head = git("rev-parse", "HEAD")
    end = finish(data)
    if (permit["parent"] != folder.name or permit["approval"] != data["approval"]
            or permit["ticket"] != ticket or permit["kind"] != job["kind"]
            or not isinstance(permit["args"], list) or permit["revision"] != head
            or timestamp(permit["since"]) != data["start"] or timestamp(permit["until"]) != end
            or git("status", "--porcelain")):
        raise ValueError("补验与原表、工单、提交或参数不符，或工作树不干净。")
    git("merge-base", "--is-ancestor", data.get("revision", data["base"]), head)
    names = supplement_scope(job, prior, permit["args"], head, git)
    minutes = permit["minutes"]
    if type(minutes) is not int or not 1 <= minutes <= min(5, job["minutes"]):
        raise ValueError("补验不得超过原短测时长和五分钟上限。")
    deadline = now + minutes * 60
    if now < data["start"] or deadline + CLEANUP > min(end - HANDOFF, job["stop"]):
        raise ValueError("原规格或工单剩余时间不足以补验、清理和交接。")
    run = dict(ticket=ticket, kind=job["kind"], args=permit["args"], cases=names,
               attempt=1, revision=head, start=now, deadline=deadline,
               approval=hashlib.sha256(raw).hexdigest())
    return permit, run


def request(data, ticket, kind, args, revision, now, short, ai):
    job = data["jobs"].get(ticket)
    if not job or job["kind"] != kind or not revision:
        raise ValueError("未登记该工单或入口。")
    prior = [r for r in data["runs"] if r["ticket"] == ticket]
    attempt = 1 if kind in atlas.SEQUENCES else len(prior) + 1
    names = cases(kind, args, short, ai)
    if attempt > job["attempts"] or data["start"] > now:
        raise ValueError("次数已用尽或时间无效。")
    if job["short"]:
        if data["frozen"] is not None:
            raise ValueError("定稿后不能再启动短测。")
        if prior:
            first = prior[0]
            if (not first["exit"] or first["revision"] == revision
                    or not set(names) <= set(first["cases"])
                    or ("--play" in args) != ("--play" in first["args"])):
                raise ValueError("只允许首次失败修正后复验受影响的用例。")
        elif args != job["args"]:
            raise ValueError("首轮参数与原授权不符。")
    elif args != job["args"] or data["frozen"] is None or revision != data["revision"]:
        raise ValueError("专项只允许定稿版本和已登记参数。")
    details, seconds = {}, job["minutes"] * 60
    if kind in perf.PARENTS:
        if data["runs"] or revision != data["base"]:
            raise ValueError("性能对照只允许清单指定的提交运行一次。")
        details["game"] = job["game"]
    if kind == atlas.SERIES and revision != job["versions"]["tested"]:
        raise ValueError("本局须使用首训八局固定受测提交。")
    if kind in atlas.SEQUENCES:
        details, seconds = atlas.next_game(job, prior)
    deadline = now + seconds
    if deadline + CLEANUP > min(finish(data) - HANDOFF, job["stop"]):
        raise ValueError("剩余时间不足以完成验证、清理和交接。")
    return dict(ticket=ticket, attempt=attempt, kind=kind, args=args, cases=names,
                revision=revision, start=now, deadline=deadline, approval=data["approval"], **details)
