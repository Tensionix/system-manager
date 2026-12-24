"""Run with python -I -B Engine/Tests/test_text_review.py. No server required."""
import importlib.util
from pathlib import Path
import unittest
from unittest.mock import patch

spec = importlib.util.spec_from_file_location('review', Path(__file__).resolve().parents[2]/'Skill/check_text.py')
review = importlib.util.module_from_spec(spec)
spec.loader.exec_module(review)


class TextReview(unittest.TestCase):
    def test_scanner(self):
        lines = ['Омск 4729-К', 'сайт https://example.org/汉', '«漢字»',
                 '~~~python', '汉', '~~~', '> 字', '`文`', 'сoхрани', '文', 'a\u200b', '\ufffd']
        self.assertEqual([x for x, _ in review.scan(lines)], [9, 10, 11, 12])

    def test_protected(self):
        line = 'Сохрани 文件 до 18:00. «OK»'
        safe = line.replace('文件', 'файл')
        for answer in (safe, safe.replace('18', '16'), safe.replace('OK', 'да'),
                       safe + '\nи ещё', safe + '汉', safe + '\x1b', line):
            with self.subTest(answer=answer):
                data = {'choices':[{'finish_reason':'stop','message':{'content':answer}}]}
                with patch.object(review, 'local', return_value=data):
                    self.assertEqual(review.suggest(line, 8081, 'inkling-local'), safe if answer == safe else None)

    def test_skip_structure_and_oversize(self):
        with patch.object(review, 'local') as client:
            for line in ['{"text":"文"}', '字'*1201, '<xml>字</xml>']:
                self.assertIsNone(review.suggest(line, 8081, 'inkling-local'))
            client.assert_not_called()


if __name__ == '__main__':
    unittest.main()

