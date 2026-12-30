"""Green-gate receipts: check.py notes the exact tree it found green, the git hooks ask for that note.

A receipt is <git common dir>/rts-green/<tree hash> (shared by all worktrees, never committed). The tree is the working
tree as `git add -A` would commit it. It says the tier (merge / medium / mega). "full" = medium or mega; a merge-tier
receipt picked its tests by the change and keeps the commit that selection started from (fork).

  merge into main (hook commit-msg): the tree of the merge commit needs a receipt that is full or whose fork is in main,
                                     and after MEDIUM_EVERY merges with no green medium the next one is refused.
  push to main (hook pre-push): the pushed tree needs a mega receipt.
  Exempt: what differs only in docs (from main, from the pushed-over commit, or from a receipted tree).
  A fast-forward runs no hook that can refuse it: post-merge only warns (the push check still holds).

  python3 -I tools/test/receipt.py hook commit-msg | pre-push | post-merge     (called by tools/git-hooks)

Owner's order (CLAUDE.md hard rule 13): after `git merge --no-ff --no-commit <branch>` in main,
  python3 -I tools/test/receipt.py owner <main checkout> "<the owner's words, and what is red>"
notes the staged tree as allowed into main. Never full: a push still asks for a green full gate.
"""
import importlib.util
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time

MAIN = "main"
MARK = "tools/test/tiers.py"  # merges are counted only since the commit that brought the three tiers
RANK = {"": 0, "merge": 1, "medium": 2, "mega": 3}
HOW = ("Run the gate on exactly this tree, then commit. In the branch's worktree: merge main into the branch if main moved, "
       "`python3 -I tools/test/check.py merge`, then `git merge --no-ff <branch>` in main. Or in main: "
       "`git merge --no-ff --no-commit <branch>`, `check.py merge`, `git commit`. Before a push: `check.py mega`. "
       "Docs: DEV_GUIDE \"Tests\".")


_CHECK = []  # check.py, loaded once: merges_since_medium asks it for every changed path


def _check():
    if _CHECK:
        return _CHECK[0]
    spec = importlib.util.spec_from_file_location("check", os.path.join(os.path.dirname(os.path.abspath(__file__)), "check.py"))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    _CHECK.append(mod)
    return mod


def git(root, *args, env=None):
    """stdout (stripped), or None when git fails."""
    r = subprocess.run(["git"] + list(args), cwd=root, capture_output=True, text=True, env=env)
    return r.stdout.strip() if r.returncode == 0 else None


def is_doc(path):
    return _check().part_of(path) == "docs"


def diff_names(root, a, b):
    """The paths that differ between two commits or trees; None when git cannot tell."""
    out = git(root, "diff", "--name-only", "--no-renames", "-z", a, b)
    return None if out is None else [p for p in out.split("\0") if p]


def docs_only(root, a, b):
    files = diff_names(root, a, b)
    return files is not None and all(is_doc(f) for f in files)


def work_tree(root):
    """The tree hash of the working tree (committed + uncommitted + untracked, not ignored), the real index untouched."""
    index = git(root, "rev-parse", "--git-path", "index")
    with tempfile.TemporaryDirectory() as tmp:
        copy = os.path.join(tmp, "index")
        if index and os.path.exists(os.path.join(root, index)):
            shutil.copy2(os.path.join(root, index), copy)  # keeps git's file-time cache: fast
        env = dict(os.environ, GIT_INDEX_FILE=copy)
        if git(root, "add", "-A", env=env) is None:
            return None
        return git(root, "write-tree", env=env)


def store(root):
    common = git(root, "rev-parse", "--git-common-dir")
    return None if common is None else os.path.join(os.path.abspath(os.path.join(root, common)), "rts-green")


def write(root, tree, full, fork, info="", tier="merge", untracked=()):
    folder = store(root)
    os.makedirs(folder, exist_ok=True)
    old = read_all(root).get(tree)
    if old and old["full"]:
        full = True  # a later selective run takes nothing away from a full one
    if old and RANK[old["tier"]] > RANK[tier]:
        tier = old["tier"]
    with open(os.path.join(folder, tree), "w", encoding="utf-8") as f:
        f.write(f"full={int(full)}\ntier={tier}\nfork={'' if fork is None else fork}\nwhen={time.strftime('%Y-%m-%d %H:%M')}\ninfo={info}\nuntracked={json.dumps(list(untracked))}\n")


def remove(root, tree):
    try:
        os.remove(os.path.join(store(root), tree))
    except (OSError, TypeError):
        pass


def read_all(root):
    folder = store(root)
    out = {}
    for name in (os.listdir(folder) if folder and os.path.isdir(folder) else []):
        kv = dict(l.split("=", 1) for l in open(os.path.join(folder, name), encoding="utf-8").read().splitlines() if "=" in l)
        out[name] = {"full": kv.get("full") == "1", "fork": kv.get("fork", ""),
                     "tier": kv.get("tier", "") if kv.get("tier", "") in RANK else "",
                     "untracked": json.loads(kv.get("untracked") or "[]")}
    return out


def after_run(root, before, failed, full, fork, info="", tier="merge"):
    """What check.py does at the end of a whole gate run: the line to print. before = work_tree() at the start."""
    now = work_tree(root)
    if before is None or now is None:
        return "receipt: none (git could not give the tree)"
    if failed:
        remove(root, before)
        return "receipt: none (red)"
    if now != before and not docs_only(root, before, now):
        changed = [f for f in diff_names(root, before, now) or [] if not is_doc(f)]
        return f"receipt: none, the tree changed during the run: {' '.join(changed[:3])}"
    loose = git(root, "ls-files", "--others", "--exclude-standard", "-z") or ""
    write(root, before, full, None if full else fork, info, tier, [p for p in loose.split("\0") if p])
    return f"receipt: tree {before[:10]} is green ({tier})"


def in_main(root, commit, tip):
    return bool(commit) and subprocess.run(["git", "merge-base", "--is-ancestor", commit, tip], cwd=root,
                                           capture_output=True).returncode == 0


def merge_allowed(root, tree, main_tip):
    if docs_only(root, main_tip, tree):
        return True
    return any((r["full"] or in_main(root, r["fork"], main_tip)) and docs_only(root, t, tree)
               for t, r in read_all(root).items())


def same_code(root, tested, tree, untracked):
    """Is `tree` the code that was tested as `tested`? Besides docs, the tested tree may hold files that were untracked
    then and are not in `tree` (another session's work in the main checkout): else no receipt there would ever match."""
    files = diff_names(root, tested, tree)
    if files is None:
        return False
    return all(f in untracked and git(root, "cat-file", "-e", f"{tree}:{f}") is None for f in files if not is_doc(f))


def receipt_info(root):
    """{tree: the info line of its receipt} (the sheet reads the owner's orders from it)."""
    folder = store(root)
    out = {}
    for name in (os.listdir(folder) if folder and os.path.isdir(folder) else []):
        text = open(os.path.join(folder, name), encoding="utf-8").read()
        out[name] = next((l[5:] for l in text.splitlines() if l.startswith("info=")), "")
    return out


def has_medium(root, tree, receipts):
    """A green medium (or mega) for the code of this tree (same_code)."""
    good = {t: r for t, r in receipts.items() if RANK[r["tier"]] >= RANK["medium"]}
    return tree in good or any(same_code(root, t, tree, r["untracked"]) for t, r in good.items())


def merges_since_medium(root, tip=MAIN):
    """Merges that brought code along main's first parents since the newest commit whose tree has a green medium (or mega)."""
    log = git(root, "log", "--first-parent", "-n", "100", "--format=%H %T %P", tip) or ""
    receipts, count = read_all(root), 0
    for line in log.splitlines():
        commit, tree, *parents = line.split()
        if git(root, "cat-file", "-e", f"{commit}:{MARK}") is None or has_medium(root, tree, receipts):
            break
        if len(parents) > 1 and not docs_only(root, parents[0], commit):
            count += 1
    return count


def medium_note(root):
    every = _check().T.MEDIUM_EVERY
    n = merges_since_medium(root)
    return (f"medium: {n} of {every} merges since the last green medium on {MAIN}"
            + (" -- run `check.py medium` on main before the next merge" if n >= every else ""))


def push_allowed(root, local, remote):
    if remote.strip("0") and docs_only(root, remote, local):
        return True
    tree = git(root, "rev-parse", local + "^{tree}")
    return tree is not None and any(r["tier"] == "mega" and docs_only(root, t, tree) for t, r in read_all(root).items())


def refuse(title):
    sys.stderr.write(f"\nreceipt gate: {title}\n{HOW}\n\n")
    return 1


def hook(root, name, stdin):
    on_main = git(root, "symbolic-ref", "-q", "--short", "HEAD") == MAIN
    if name == "commit-msg":
        if not on_main or git(root, "rev-parse", "-q", "--verify", "MERGE_HEAD") is None:
            return 0
        tree = git(root, "write-tree")  # the index git is committing
        if tree and merge_allowed(root, tree, "HEAD"):
            every = _check().T.MEDIUM_EVERY
            if docs_only(root, "HEAD", tree) or has_medium(root, tree, read_all(root)) or merges_since_medium(root, "HEAD") < every:
                return 0
            return refuse(f"{every} merges into {MAIN} since the last green medium run: run `python3 -I tools/test/check.py medium` "
                          "on main (or on this merge with --no-commit), then commit.")
        branch = git(root, "rev-parse", "MERGE_HEAD^{tree}")  # gated the branch, but the merge is not that tree?
        near = diff_names(root, branch, tree) if tree and branch in read_all(root) else None
        return refuse(f"this merge into {MAIN} has no green gate for its tree ({(tree or '?')[:10]})"
                      + (f"; the gated branch differs in: {' '.join(near[:4])}" if near else "") + ".")
    if name == "post-merge":
        # a fast-forward leaves no merge commit: nothing could refuse it
        head, old = git(root, "rev-parse", "HEAD"), git(root, "rev-parse", "-q", "--verify", "ORIG_HEAD")
        if on_main and old and head and git(root, "rev-parse", "-q", "--verify", "HEAD^2") is None \
                and not merge_allowed(root, git(root, "rev-parse", "HEAD^{tree}"), old):
            sys.stderr.write(f"\nreceipt gate: WARNING, {MAIN} was fast-forwarded to a tree with no green gate. Undo with "
                             f"`git reset --keep {old[:10]}` and merge with --no-ff. {HOW}\n\n")
        return 0
    if name == "pre-push":
        for line in stdin.splitlines():
            f = line.split()
            if len(f) == 4 and f[2] == f"refs/heads/{MAIN}" and f[1].strip("0") and not push_allowed(root, f[1], f[3]):
                return refuse(f"a push to {MAIN} needs a green MEGA gate (`check.py mega`) for the pushed tree.")
        return 0
    raise SystemExit(__doc__)


def owner_order(where, words):
    """The owner ordered this one merge without a green gate: note the tree about to be committed, never as full."""
    root = git(where, "rev-parse", "--show-toplevel")
    if not words.strip() or root is None or git(root, "rev-parse", "-q", "--verify", "MERGE_HEAD") is None:
        raise SystemExit('receipt owner: needs a merge in progress and the owner\'s words')
    tree = git(root, "write-tree")
    write(root, tree, False, git(root, "rev-parse", "HEAD"), "OWNER ORDER: " + " ".join(words.split()))
    print(f"receipt: tree {tree[:10]} allowed into {MAIN} by the owner's order")


if __name__ == "__main__":
    if len(sys.argv) == 4 and sys.argv[1] == "owner":
        owner_order(sys.argv[2], sys.argv[3])
        sys.exit(0)
    if len(sys.argv) < 3 or sys.argv[1] != "hook":
        raise SystemExit(__doc__)
    top = git(os.getcwd(), "rev-parse", "--show-toplevel")
    sys.exit(hook(top, sys.argv[2], sys.stdin.read() if sys.argv[2] == "pre-push" else ""))
