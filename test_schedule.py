import datetime as dt
import re
import unittest
from unittest.mock import patch
from pathlib import Path

from ops.collection_window import CRONS, KST, allowed, permit, scheduled_time
from ops import dispatch_menu


class Schedule(unittest.TestCase):
    def test_workflow_has_one_unique_cron_per_slot(self):
        cron = re.findall(r"^    - cron: '(.*)'$", Path(".github/workflows/menu.yml").read_text(), re.M)
        self.assertEqual(cron, list(CRONS))
        self.assertEqual(len(cron), 13)

    def test_different_morning_slots_have_different_lower_bounds(self):
        now = dt.datetime(2026, 12, 23, 7, 45, tzinfo=KST)
        self.assertTrue(allowed(now, "30 22 * * *", "schedule"))
        self.assertFalse(allowed(now, "30 23 * * *", "schedule"))
        self.assertEqual(scheduled_time(now, "30 22 * * *").minute, 30)

    def test_final_slot_grace_and_midnight(self):
        slot = dt.datetime(2026, 12, 23, 13, tzinfo=KST)
        self.assertTrue(permit(slot + dt.timedelta(minutes=5), "", "workflow_dispatch", slot.isoformat()))
        self.assertFalse(permit(slot + dt.timedelta(minutes=16), "", "workflow_dispatch", slot.isoformat()))
        self.assertFalse(permit(slot + dt.timedelta(days=1), "", "workflow_dispatch", slot.isoformat()))

    def test_skipped_and_preserved_runs_do_not_count_as_collection(self):
        slot = dt.datetime(2026, 12, 23, 13, tzinfo=KST)
        now = slot + dt.timedelta(minutes=5)
        run = dict(id=1, event="workflow_dispatch", status="completed", conclusion="success",
                   created_at=slot.isoformat(), updated_at=now.isoformat(), jobs_url="jobs")
        for collected in (False, True):
            with self.subTest(collected=collected):
                steps = [dict(name="Prepare Firebase files", conclusion="success")]
                if collected:
                    steps.append(dict(name="Collect public menus", conclusion="success",
                                      completed_at=now.isoformat()))
                with patch.object(dispatch_menu, "read_json", side_effect=[
                    {"workflow_runs": [run]}, {"jobs": [{"steps": steps}]}
                ]):
                    status = dispatch_menu.collection_status(slot, now, "test")
                    self.assertEqual(bool(status), collected)
