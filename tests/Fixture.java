import java.awt.image.BufferedImage;
import java.io.*;
import java.nio.file.Files;
import java.util.*;
import javax.imageio.ImageIO;
import com.example.picencrypt.utils.*;
import com.example.picencrypt.utils.ImageScramble.Image;

// Compile against the unmodified upstream Java classes from PicEncrypt.
public class Fixture {
    static ImageScramble forMethod(int method, Image im, String param) {
        return switch (method) {
            case 1 -> new TomatoScramble(im,Double.parseDouble(param));
            case 2 -> new BlockScramble(im,param);
            case 3 -> new RowPixelScramble(im,param);
            case 4 -> new PerPixelScramble(im,param);
            case 5 -> new PicEncryptRowScramble(im,Double.parseDouble(param));
            case 6 -> new PicEncryptRowColumnScramble(im,Double.parseDouble(param));
            default -> throw new IllegalArgumentException();
        };
    }
    public static void main(String[] args) throws Exception {
        var lines = Files.readAllLines(new File(args[0]).toPath());
        var converted = new HashSet<String>();
        for(String line : lines) {
            if(line.isBlank() || line.startsWith("#")) continue;
            String[] f = line.split("\t",-1);
            var src = ImageIO.read(new File(f[0]));
            int w=src.getWidth(),h=src.getHeight();
            var im = new Image(src.getRGB(0,0,w,h,null,0,w),w,h);
            if(args.length>1 && converted.add(f[0])){
                var p=new BufferedImage(w,h,BufferedImage.TYPE_INT_ARGB);
                p.setRGB(0,0,w,h,im.getPixels(),0,w);
                var dest=new File(args[1],new File(f[0]).getName()+".png");
                dest.getParentFile().mkdirs();
                ImageIO.write(p,"png",dest);
            }
            int n=Integer.parseInt(f[3]);
            for(int i=0; i<Math.abs(n); i++) {
                var transform=forMethod(Integer.parseInt(f[2]),im,f[4]);
                im=n>0?transform.encrypt():transform.decrypt();
            }
            var out=new BufferedImage(im.getWidth(),im.getHeight(),BufferedImage.TYPE_INT_ARGB);
            out.setRGB(0,0,im.getWidth(),im.getHeight(),im.getPixels(),0,im.getWidth());
            var path = new File(f[1]); path.getParentFile().mkdirs();
            ImageIO.write(out,"png",path);
        }
        System.out.println("Reference images generated: "+lines.size());
    }
}
