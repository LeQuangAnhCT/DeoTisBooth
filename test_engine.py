import tempfile, unittest, json
from pathlib import Path
from PIL import Image
from engine import LAYOUTS,compose,demo_frame,save_session
class EngineTest(unittest.TestCase):
    def test_layouts(self):
        for name,(w,h,n) in LAYOUTS.items():
            with self.subTest(name=name):self.assertEqual(compose([demo_frame(i) for i in range(n)],name,'TEST').size,(w,h))
    def test_wrong_count(self):
        with self.assertRaises(ValueError):compose([], 'Strip 2x6','test')
    def test_session(self):
        with tempfile.TemporaryDirectory() as tmp:
            result=save_session(tmp,'../CON',[demo_frame()], 'Single 4x6','TEST','#ffffff');self.assertTrue(result.is_file());self.assertTrue(result.is_relative_to(Path(tmp)));self.assertEqual(Image.open(result).info['dpi'],(300,300));self.assertEqual(json.loads((result.parent/'session.json').read_text())['count'],1);self.assertTrue((result.parent/'original-01.jpg').is_file())
    def test_overlay(self):
        with tempfile.TemporaryDirectory() as tmp:
            p=Path(tmp)/'overlay.png';Image.new('RGBA',(10,10),(255,0,0,255)).save(p);out=compose([demo_frame()],'Single 4x6','TEST',overlay=p);self.assertEqual(out.getpixel((0,0)),(255,0,0))
if __name__=='__main__':unittest.main()
